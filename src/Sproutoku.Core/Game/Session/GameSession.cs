using Sproutoku.Core.Game.Boards;
using Sproutoku.Core.Game.Input;
using Sproutoku.Core.Game.Levels;
using Sproutoku.Core.Game.Tools;
using Sproutoku.Core.Game.Saving;
using Sproutoku.Core.Gardens.Puzzles;
using Sproutoku.Core.Gardens.Solving;

namespace Sproutoku.Core.Game.Session;

/// <summary>
/// One player's game: the level being played, its board, and the rules for moving between gardens.
/// The page passes input in and shows what comes back. Every rule lives here, so the whole game flow can be unit tested without a phone or a window.
/// </summary>
public sealed class GameSession {
    private readonly DoubleTapDetector _doubleTap;

    // The board from just before the last single tap, so a double tap can take that tap back.
    private Board? _boardBeforeTap;

    // The drag in progress. Null when there is none; Undecided until the drag reaches an empty or ✕ cell.
    private enum DragMode { Undecided, Mark, Clear }
    private DragMode? _dragMode;

    // The level's board, set aside while an extra garden is played. Null when playing the level itself.
    private Board? _levelBoard;

    // True once a tool from the shed has been used on this board, Unlimited tools included, so it can't be flawless.
    // A new garden and Try again start a fresh board, so they clear it.
    private bool _usedShedTool;

    // The level board's flag, set aside with it while an extra garden is played.
    private bool _levelUsedShedTool;

    private GameSession(LevelGarden levelGarden, Board board, ToolShed shed, bool usedShedTool, DoubleTapDetector doubleTap) {
        LevelGarden = levelGarden;
        Board = board;
        Shed = shed;
        _usedShedTool = usedShedTool;
        _doubleTap = doubleTap;
    }

    /// <summary>
    /// The level being played: its number, seed, recipe and garden. An extra garden doesn't change it.
    /// </summary>
    public LevelGarden LevelGarden { get; private set; }

    /// <summary>
    /// The level being played; 1 is the first garden.
    /// </summary>
    public int Level => LevelGarden.Level;

    /// <summary>
    /// The level's seed, shown in debug builds.
    /// </summary>
    public ulong Seed => LevelGarden.Seed;

    /// <summary>
    /// The current garden as the player sees it.
    /// </summary>
    public Board Board { get; private set; }

    /// <summary>
    /// The player's tool shed. It carries through every garden, extra gardens too: a new garden and Try again don't refill it.
    /// </summary>
    public ToolShed Shed { get; private set; }

    // The open hint as the worm gave it. OpenHint is what's still left of it, worked out from this every time,
    // so a rule-out the player marks and then clears again comes back.
    private WormHint? _givenHint;

    /// <summary>
    /// The worm's hint, or null. It stays open while the player keeps playing and shows only what's still left to do.
    /// It closes when it's applied or closed, once the player has done all of it, or on a new garden.
    /// </summary>
    public WormHint? OpenHint { get; private set; }

    /// <summary>
    /// Whether the board is focused on the open hint. While it is, the board ignores taps, drags and keys.
    /// The player can Apply, or unfocus and keep playing.
    /// </summary>
    public bool IsHintFocused { get; private set; }

    /// <summary>
    /// For testing (a debug Journal option): Tools are never spent. Not saved.
    /// </summary>
    public bool UnlimitedTools { get; set; }

    /// <summary>
    /// True if a tool can be used now: there's one left (or the Unlimited tools option is on) and the garden isn't over.
    /// </summary>
    public bool CanUse(ShedTool tool) => !Board.IsFinished && (Shed.Has(tool) || UnlimitedTools);

    /// <summary>
    /// True while playing a garden outside the levels. Finishing it returns to the level.
    /// </summary>
    public bool IsExtraGarden => _levelBoard is not null;

    /// <summary>
    /// True when this garden may start over: only after running out of sun (Try again). There's always a next garden, so a solved one moves on.
    /// </summary>
    public bool CanRestart => Board.IsOutOfSun;

    /// <summary>
    /// Picks up from a save, or starts at Garden 1 when there's no usable save.
    /// </summary>
    public static GameSession Resume(GameSave? save, DoubleTapDetector? doubleTap = null) {
        var point = GameSave.Resume(save);
        return new GameSession(point.Garden, point.Board, point.Shed, point.UsedShedTool, doubleTap ?? new DoubleTapDetector());
    }

    /// <summary>
    /// What to store so this game can be resumed later: the level's board and the shed. An extra garden's board is never saved.
    /// </summary>
    public GameSave ToSave() => _levelBoard is { } levelBoard
        ? GameSave.From(Level, levelBoard, Shed, _levelUsedShedTool)
        : GameSave.From(Level, Board, Shed, _usedShedTool);

    /// <summary>
    /// What finishing this garden earned for the shed. Null until the garden is solved; a new garden clears it.
    /// </summary>
    public ShedReward? Reward { get; private set; }

    /// <summary>
    /// Moves on once this garden is solved: back to the level after an extra garden, otherwise to the next level.
    /// A garden can never be advanced past twice. Returns false mid-garden.
    /// </summary>
    public bool TryAdvance() {
        if (!Board.IsSolved) {
            return false;
        }

        if (_levelBoard is { } levelBoard) {
            _levelBoard = null;
            SetGarden(LevelGarden, levelBoard);
            _usedShedTool = _levelUsedShedTool;
            return true;
        }

        StartLevel(Level + 1);
        return true;
    }

    /// <summary>
    /// Moves on to the next level using a garden grown ahead of time.
    /// Same rule as <see cref="TryAdvance()"/>: only once this garden is solved, and only to the very next level.
    /// Returns false otherwise, including during an extra garden and for a garden that arrives late, after a reset or skip changed the level.
    /// </summary>
    public bool TryAdvance(LevelGarden next) {
        ArgumentNullException.ThrowIfNull(next);

        if (!Board.IsSolved || IsExtraGarden || next.Level != Level + 1) {
            return false;
        }

        GoToLevel(next);
        return true;
    }

    /// <summary>
    /// Starts this garden again after running out of sun. Returns false otherwise. The shed isn't refilled.
    /// </summary>
    public bool TryRestart() {
        if (!CanRestart) {
            return false;
        }

        SetGarden(LevelGarden, Board.Restart());
        return true;
    }

    /// <summary>
    /// Jumps to a level's garden, fresh: Garden 1 after a progress reset, or the dev skip. Returns false below level 1.
    /// </summary>
    public bool GoToLevel(int level) {
        if (level < 1) {
            return false;
        }

        GoToLevel(GardenLevels.ForLevel(level));
        return true;
    }

    /// <summary>
    /// Jumps to a level whose garden is already grown, for example off the main thread so the screen doesn't freeze.
    /// </summary>
    public void GoToLevel(LevelGarden levelGarden) {
        ArgumentNullException.ThrowIfNull(levelGarden);

        _levelBoard = null;
        SetGarden(levelGarden, levelGarden.Start());
    }

    /// <summary>
    /// Starts the whole game over after Reset all progress: this level's garden, fresh, and the shed back to what a new player has.
    /// </summary>
    public void StartOver(LevelGarden levelGarden) {
        GoToLevel(levelGarden);
        Shed = ToolShed.NewPlayer;
    }

    /// <summary>
    /// Plays a garden outside the levels, setting the level's board aside until this one is solved.
    /// Playing another extra garden on top keeps the same level board waiting. It uses the same shed.
    /// </summary>
    public void PlayExtraGarden(Puzzle puzzle) {
        ArgumentNullException.ThrowIfNull(puzzle);

        if (_levelBoard is null) {
            _levelBoard = Board;
            _levelUsedShedTool = _usedShedTool;
        }

        SetGarden(LevelGarden, Board.Start(puzzle));
    }

    // A level's garden, fresh.
    private void StartLevel(int level) => GoToLevel(GardenLevels.ForLevel(level));

    // A new garden forgets the last tap, so a tap on the old garden can't pair up with one on the new one.
    private void SetGarden(LevelGarden levelGarden, Board board) {
        LevelGarden = levelGarden;
        Board = board;
        Reward = null;
        _usedShedTool = false;
        CloseHint();
        _doubleTap.Reset();
        _boardBeforeTap = null;
        _dragMode = null;
    }

    #region Actions
    /// <summary>
    /// A tap on a cell at a time in milliseconds.
    /// A single tap toggles ✕.
    /// A second tap on the same cell soon after takes the first tap back and tries to plant on the cell as it was before.
    /// A finished garden ignores taps.
    /// </summary>
    public TapResult Tap(Cell cell, long timeMs) {
        if (Board.IsFinished || IsHintFocused) {
            return new TapResult(TapOutcome.Ignored, EndedGarden: false);
        }

        if (_doubleTap.RegisterTap(cell, timeMs) && _boardBeforeTap is not null) {
            var result = _boardBeforeTap.TryPlant(cell);
            Board = result.Board;
            _boardBeforeTap = null;
            UpdateHint();

            return Planted(ToTapOutcome(result.Outcome));
        }

        var before = Board;
        _boardBeforeTap = before;
        Board = before.ToggleMark(cell);
        UpdateHint();

        var markOutcome = ReferenceEquals(Board, before) ? TapOutcome.Ignored : TapOutcome.MarkToggled;
        return new TapResult(markOutcome, EndedGarden: false);
    }

    /// <summary>
    /// Starts a drag.
    /// The first empty or ✕ cell the drag passes decides whether it marks or clears.
    /// Also ends any half-finished double tap.
    /// </summary>
    public void BeginDrag() {
        _dragMode = DragMode.Undecided;
        _doubleTap.Reset();
        _boardBeforeTap = null;
    }

    /// <summary>
    /// The drag passing over a cell.
    /// Marking only fills empty cells and clearing only clears ✕ cells;
    /// planted, wilted and revealed cells are never touched, and a drag never plants.
    /// Returns true if the cell changed.
    /// </summary>
    public bool DragOver(Cell cell) {
        if (_dragMode is null || Board.IsFinished || IsHintFocused) {
            return false;
        }

        var state = Board[cell];

        if (_dragMode == DragMode.Undecided) {
            if (state == CellState.Empty) {
                _dragMode = DragMode.Mark;
            } else if (state == CellState.Marked) {
                _dragMode = DragMode.Clear;
            } else {
                return false; // A locked cell: keep looking for the cell that decides.
            }
        }

        bool changes = _dragMode == DragMode.Mark
            ? state == CellState.Empty
            : state == CellState.Marked;
        if (!changes) {
            return false;
        }

        Board = Board.ToggleMark(cell);
        UpdateHint();
        return true;
    }

    /// <summary>
    /// Ends the drag in progress, if any.
    /// </summary>
    public void EndDrag() {
        _dragMode = null;
    }

    /// <summary>
    /// Asks the worm for the next step, spends one Worm (unless tools are unlimited) and focuses the board on it.
    /// Returns null and spends nothing if there's no Worm left, the garden is over, or there's nothing left to work out.
    /// Asking again while a hint is open focuses it again for free.
    /// </summary>
    public WormHint? UseWorm() {
        if (OpenHint is not null) {
            FocusHint();
            return OpenHint;
        }
        if (!CanUse(ShedTool.Worm)) return null;

        var hint = WormHelperTool.HintFor(Board);
        if (hint is null) return null;

        Spend(ShedTool.Worm);

        _givenHint = hint;
        OpenHint = hint;
        FocusHint();
        return hint;
    }

    /// <summary>
    /// Makes what's left of the open hint: grows its plants (always correct, so no sun is spent) and reveals its rule-outs.
    /// Closes the hint. Does nothing if no hint is open.
    /// </summary>
    public TapResult ApplyHint() {
        if (OpenHint is not { } hint) {
            return new TapResult(TapOutcome.Ignored, EndedGarden: false);
        }

        CloseHint();
        ForgetLastTap(); // A tap from before the hint can't pair with one after it and take the hint's changes back.

        var board = Board;
        foreach (var cell in hint.Plants) {
            board = board.TryPlant(cell).Board; // Planting works on a ✕ too, so a wrong ✕ is replaced.
        }

        foreach (var cell in hint.RuleOuts) {
            board = board.RevealEmpty(cell); // Only cells still empty: OpenHint keeps up with the board, so the player's own ✕ stays a ✕.
        }

        Board = board;
        return Planted(hint.Plants.Count > 0 ? TapOutcome.Grew : TapOutcome.Revealed);
    }

    /// <summary>
    /// Focuses the board on the open hint again. Does nothing if no hint is open.
    /// </summary>
    public void FocusHint() {
        if (OpenHint is null) return;

        ForgetLastTap();
        IsHintFocused = true;
    }

    /// <summary>
    /// Takes the focus off the hint so the player can keep playing. The hint stays open.
    /// </summary>
    public void UnfocusHint() => IsHintFocused = false;

    /// <summary>
    /// Puts the hint away without applying it.
    /// </summary>
    public void CloseHint() {
        _givenHint = null;
        OpenHint = null;
        IsHintFocused = false;
    }

    // After the player changes the board: the open hint is what's still left of the worm's hint, and closes once nothing is.
    private void UpdateHint() {
        OpenHint = _givenHint?.LeftToDo(Board);
        if (OpenHint is null) {
            CloseHint();
        }
    }

    /// <summary>
    /// Seedling: grows the correct plant of a random bed that doesn't have one yet. Costs no sun and places no ✕ marks.
    /// Does nothing and spends nothing if none are left or the garden is over.
    /// </summary>
    public TapResult UseSeedling() {
        if (!CanUse(ShedTool.Seedling) || SeedlingTool.CellFor(Board, Random.Shared) is not { } cell) {
            return new TapResult(TapOutcome.Ignored, EndedGarden: false);
        }

        ForgetLastTap();
        Spend(ShedTool.Seedling);
        Board = Board.TryPlant(cell).Board;
        UpdateHint();
        return Planted(TapOutcome.Grew);
    }

    /// <summary>
    /// Water: reveals up to three random cells that hold no plant (see <see cref="WateringCanTool"/>). They lock.
    /// Does nothing and spends nothing if none are left, the garden is over, or no empty cell without a plant is left.
    /// </summary>
    public TapResult UseWater() {
        var cells = CanUse(ShedTool.Water) ? WateringCanTool.CellsFor(Board, Random.Shared) : [];
        if (cells.Count == 0) {
            return new TapResult(TapOutcome.Ignored, EndedGarden: false);
        }

        ForgetLastTap();
        Spend(ShedTool.Water);

        var board = Board;
        foreach (var cell in cells) {
            board = board.RevealEmpty(cell);
        }

        Board = board;
        UpdateHint();
        return new TapResult(TapOutcome.Revealed, EndedGarden: false);
    }

    /// <summary>
    /// Whether the rake has anything to clear: a ✕ the player placed, on a garden that isn't over.
    /// </summary>
    public bool CanRake => !Board.IsFinished && Board.CountOf(CellState.Marked) > 0;

    /// <summary>
    /// The rake: clears every ✕ the player placed (see <see cref="Board.ClearMarks"/>), and closes an open Worm hint,
    /// which may have relied on them. Revealed cells stay. Unlimited: it has no count.
    /// </summary>
    public TapResult Rake() {
        if (!CanRake) {
            return new TapResult(TapOutcome.Ignored, EndedGarden: false);
        }

        ForgetLastTap();
        CloseHint();
        Board = Board.ClearMarks();
        return new TapResult(TapOutcome.Raked, EndedGarden: false);
    }
    #endregion

    #region Keyboard Actions
    /// <summary>
    /// Toggles a cell's ✕ straight away, with no double-tap timing (keyboard: Space or X).
    /// </summary>
    public TapResult ToggleMark(Cell cell) {
        ForgetLastTap();
        if (Board.IsFinished || IsHintFocused) {
            return new TapResult(TapOutcome.Ignored, EndedGarden: false);
        }

        var before = Board;
        Board = before.ToggleMark(cell);
        UpdateHint();

        var outcome = ReferenceEquals(Board, before) ? TapOutcome.Ignored : TapOutcome.MarkToggled;
        return new TapResult(outcome, EndedGarden: false);
    }

    /// <summary>
    /// Tries to plant straight away, with no double-tap timing (keyboard: Enter).
    /// Works on empty and ✕ cells, like a double tap.
    /// </summary>
    public TapResult Plant(Cell cell) {
        ForgetLastTap();
        if (Board.IsFinished || IsHintFocused) {
            return new TapResult(TapOutcome.Ignored, EndedGarden: false);
        }

        var result = Board.TryPlant(cell);
        Board = result.Board;
        UpdateHint();
        return Planted(ToTapOutcome(result.Outcome));
    }

    private static TapOutcome ToTapOutcome(PlantOutcome outcome) => outcome switch {
        PlantOutcome.Grew => TapOutcome.Grew,
        PlantOutcome.Wilted => TapOutcome.Wilted,
        _ => TapOutcome.Ignored,
    };

    // Every way a plant can grow ends here: if it finished the garden, the reward is given before anyone sees the end screen.
    private TapResult Planted(TapOutcome outcome) {
        RewardIfSolved();
        return new TapResult(outcome, Board.IsFinished);
    }

    // Gives what a garden earns, once, the moment it's solved: a Hard garden one tool and a Super hard garden two, however they were grown,
    // and a flawless garden (no mistakes, no tool from the shed) that's Medium or harder one more. Extra gardens have no tier or grade, so they earn nothing.
    private void RewardIfSolved() {
        if (!Board.IsSolved || Reward is not null) return;

        if (IsExtraGarden) {
            Reward = ShedReward.None;
            return;
        }

        var tier = LevelGarden.Recipe.Tier;
        bool flawless = !_usedShedTool && Board.Mistakes == 0 && LevelGarden.Garden.Grade >= DifficultyGrade.Medium;
        int count = ShedReward.ForTier(tier) + (flawless ? ShedReward.ForFlawless : 0);
        Reward = count == 0 ? ShedReward.None : AddToShed(count) with { Tier = tier, Flawless = flawless };
    }

    // Adds tools to the shed one at a time, each to the tool the player has fewest of. Ones that don't fit are counted as missed.
    private ShedReward AddToShed(int count) {
        var added = new List<ShedTool>();
        int missed = 0;
        for (int i = 0; i < count; i++) {
            if (Shed.NextReward is { } tool) {
                Shed = Shed.Add(tool);
                added.Add(tool);
            } else {
                missed++;
            }
        }

        return new ShedReward(GardenTier.Normal, Flawless: false, added, missed);
    }

    // Spends one of a tool, unless the developer option makes them unlimited. Either way the board is no longer flawless.
    private void Spend(ShedTool tool) {
        _usedShedTool = true;
        if (!UnlimitedTools) {
            Shed = Shed.Spend(tool);
        }
    }

    // Ends any half-finished double tap, so the next tap starts fresh.
    private void ForgetLastTap() {
        _doubleTap.Reset();
        _boardBeforeTap = null;
    }
    #endregion
}
