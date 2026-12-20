using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sproutoku.App.Services;
using Sproutoku.Core.Game.Boards;
using Sproutoku.Core.Game.Levels;
using Sproutoku.Core.Game.Tools;
using Sproutoku.Core.Game.Session;
using System.Diagnostics;
using Cell = Sproutoku.Core.Gardens.Puzzles.Cell;

namespace Sproutoku.App.Pages;

/// <summary>
/// The garden screen's state and actions: everything about the game the page shows, and none of how it looks.
/// It owns the <see cref="GameSession"/>, saves after every change, and moves between gardens.
/// The page binds to its properties and commands, and passes in the cells the player taps, drags and keys.
/// Each region is one part of the screen, so it can move with that part when it becomes its own control.
/// </summary>
public sealed partial class GardenPageViewModel : ObservableObject {
    private readonly GameStorage _gameStorage;
    private readonly Haptics _haptics;
    private readonly LevelPreparer _levels;
    private readonly Dialogs _dialogs;

    public GardenPageViewModel(GameStorage gameStorage, Haptics haptics, LevelPreparer levels, Dialogs dialogs) {
        _gameStorage = gameStorage;
        _haptics = haptics;
        _levels = levels;
        _dialogs = dialogs;
    }

    /// <summary>
    /// The board or the open hint changed: redraw the garden and fade any spent sun.
    /// </summary>
    public event EventHandler? BoardChanged;

    /// <summary>
    /// A new garden is on show (a new level, Try again, a reset, or back from a test garden): rebuild the sun meter and forget hover and focus.
    /// </summary>
    public event EventHandler? GardenStarted;

    #region Loading and saving
    // The game itself: level, board and every rule. Null only for the moment the saved level is growing at startup.
    private GameSession? _session;
    private GameSession Session => _session ?? throw new InvalidOperationException("The game hasn't loaded yet.");

    /// <summary>
    /// Whether the game has loaded. Until then, the page ignores input.
    /// </summary>
    public bool IsLoaded => _session is not null;

    // The one load of the saved game, started by Home as soon as the app opens.
    private Task? _loading;

    /// <summary>
    /// Picks up where the player left off, or starts at Garden 1. The saved level may need growing, so it loads off the main thread.
    /// Safe to call from every screen: the game loads once, and later callers wait for that same load.
    /// </summary>
    public Task LoadAsync() => _loading ??= LoadSavedGameAsync();

    private async Task LoadSavedGameAsync() {
        Info = "Growing your garden…";
        var save = _gameStorage.Load();
        _session = await Task.Run(() => GameSession.Resume(save));
        ShowNewGarden(save is null ? GardenInfo() : "Welcome back");
    }

    private void Save() => _gameStorage.Save(Session.ToSave());

    // Something the page shows changed: every binding reads again, the tools recheck whether they work, and the garden redraws.
    private void Refresh() {
        OnPropertyChanged(string.Empty);
        UseWormCommand.NotifyCanExecuteChanged();
        UseSeedlingCommand.NotifyCanExecuteChanged();
        UseWaterCommand.NotifyCanExecuteChanged();
        RakeCommand.NotifyCanExecuteChanged();
        BoardChanged?.Invoke(this, EventArgs.Empty);
    }
    #endregion

    #region Levels
    // A garden that's new on screen: show it and save. Grows the next level meanwhile, and lets go of levels already passed.
    private void ShowNewGarden(string info) {
        Info = info;
        Save();

        if (!Session.IsExtraGarden) {
            _levels.Prepare(Session.Level + 1);
            _levels.ForgetBelow(Session.Level);
        }

        GardenStarted?.Invoke(this, EventArgs.Empty);
        Refresh();
    }

    // Jumps to a level, fresh.
    // A level that isn't ready grows in the background with a gentle note meanwhile.
    // With eraseProgress, the saved progress is erased once the level is ready (see ResetProgressAsync).
    private async Task JumpToLevelAsync(int level, bool eraseProgress = false) {
        if (!_levels.IsReady(level)) {
            Info = $"Growing Garden {level}…";
        }

#if DEBUG
        var timer = Stopwatch.StartNew();
#endif
        var levelGarden = await _levels.GetAsync(level);

        // Erased only now, right before the new garden is shown and saved, with nothing in between.
        // The old garden can still be played while the level grows, and any save it makes is erased here too.
        if (eraseProgress) {
            _gameStorage.ResetProgress();
            Session.StartOver(levelGarden);
        } else {
            Session.GoToLevel(levelGarden);
        }
#if DEBUG
        ShowNewGarden($"{GardenInfo()} · {timer.ElapsedMilliseconds} ms");
#else
        ShowNewGarden(GardenInfo());
#endif
    }

    // Moves on to the next level. It's usually grown already; if not, a gentle note shows while it finishes.
    private async Task AdvanceAsync() {
        int next = Session.Level + 1;
        if (!_levels.IsReady(next)) {
            Info = "Growing your next garden…";
        }

        var levelGarden = await _levels.GetAsync(next);

        // Refused if a reset or skip changed the level while it grew; that garden is simply not used.
        if (Session.TryAdvance(levelGarden)) {
            ShowNewGarden(GardenInfo());
        }
    }

    /// <summary>
    /// Erases all progress and starts again at Garden 1, after asking. Settings are kept.
    /// Returns true if the player went ahead.
    /// </summary>
    public async Task<bool> ResetProgressAsync() {
        bool erase = await _dialogs.ConfirmAsync(
            "Reset all progress?",
            "This erases every garden you've grown and everything you've earned, and starts you again at Garden 1. Your settings stay as they are. It can't be undone.",
            "Erase my progress",
            "Keep my progress");

        if (!erase) return false;

        await LoadAsync(); // From Home, the game may still be loading.
        await JumpToLevelAsync(1, eraseProgress: true);
        return true;
    }
    #endregion

    #region End of garden
    // Rough end-of-garden screens until the real sheets are designed.
    // The session decides whether moving on or starting over is allowed; this only asks.
    // async void: nothing awaits this UI flow (see AGENTS.md).
    private async void ShowEndOfGarden() {
        var board = Session.Board;

        // Let the last plant grow or the last sun fade before the screen appears.
        await Task.Delay(500);

        // The Journal still works during the wait. If a reset or skip changed the garden, this screen is stale.
        if (!ReferenceEquals(Session.Board, board)) return;

        if (board.IsSolved) {
            _haptics.GardenComplete();

            bool extra = Session.IsExtraGarden;
            string stats =
                $"{(extra ? "Test garden" : $"Garden {Session.Level}")}\n" +
                $"Suns left: {board.SunsLeft} of {board.StartingSuns}\n" +
                $"Mistakes: {board.Mistakes}\n" +
                $"Beds: {board.Size}";

            // Every grown garden gets a cheer; one that earned tools cheers for those.
            string cheer = Session.Reward is { IsEarned: true } reward ? RewardText(reward) : GardenCheer(board);

            await _dialogs.AlertAsync("Garden complete", $"{cheer}\n\n{stats}", extra ? $"Back to Garden {Session.Level}" : "Next garden");

            if (extra) {
                if (Session.TryAdvance()) {
                    ShowNewGarden("Back to your garden");

                    // A level finished before the test garden started gets its end screen again.
                    if (Session.Board.IsFinished) {
                        ShowEndOfGarden();
                    }
                }
            } else {
                await AdvanceAsync();
            }

            return;
        }

        _haptics.OutOfSun();
        await _dialogs.AlertAsync("Your garden needs more sun", "All your suns are spent. Give this garden a fresh start.", "Try again");

        if (Session.TryRestart()) {
            ShowNewGarden("A fresh start");
        }
    }
    #endregion

    #region Garden sign and info
    /// <summary>
    /// The name on the garden sign.
    /// </summary>
    public string GardenName => _session is null ? "" : Session.IsExtraGarden ? "Test garden" : $"Garden {Session.Level}";

    /// <summary>
    /// The level being played, or 1 while loading. A saved garden that was already finished resumes on the next level.
    /// </summary>
    public int Level => _session?.Level ?? 1;

    private string _info = "";

    /// <summary>
    /// The info line: the garden's size and tags, or a short note like "Growing your garden…".
    /// </summary>
    public string Info {
        get => _info;
        private set => SetProperty(ref _info, value);
    }

    // The garden's tags until the real ones exist (#91): Hard, Super hard, One sun. None for a test garden.
    private List<string> Tags() {
        if (Session.IsExtraGarden) return [];

        var recipe = Session.LevelGarden.Recipe;
        List<string> tags = [];
        if (recipe.Tier == GardenTier.Hard) tags.Add("Hard");
        if (recipe.Tier == GardenTier.SuperHard) tags.Add("Super hard");
        if (recipe.IsOneSun) tags.Add("One sun");
        return tags;
    }

    // The info line for a level: size and tags. Debug adds the grade, style and seed.
    private string GardenInfo() {
        var recipe = Session.LevelGarden.Recipe;
        List<string> parts = [$"{recipe.Size} × {recipe.Size}", .. Tags()];
#if DEBUG
        parts.Add(Session.LevelGarden.Garden.Grade.ToString());
        parts.Add(Session.LevelGarden.Garden.Style.ToString());
        parts.Add($"seed {Session.Seed}");
#endif
        return string.Join(" · ", parts);
    }
    #endregion

    #region Sun meter
    /// <summary>
    /// How many suns the garden started with: how many slots the sun meter has.
    /// </summary>
    public int StartingSuns => _session?.Board.StartingSuns ?? 0;

    /// <summary>
    /// How many suns are still bright.
    /// </summary>
    public int SunsLeft => _session?.Board.SunsLeft ?? 0;

    /// <summary>
    /// What a screen reader says for the sun meter.
    /// </summary>
    public string SunsDescription => $"{SunsLeft} of {StartingSuns} suns left";
    #endregion

    #region Garden view
    /// <summary>
    /// The board to draw, or null while loading.
    /// </summary>
    public Board? Board => _session?.Board;

    /// <summary>
    /// Developer view: ring every solution cell (debug Journal option). Drawing only.
    /// </summary>
    public bool ShowSolution { get; private set; }

    /// <summary>
    /// A tap on a cell: a ✕, or a plant if it's the second tap of a double tap.
    /// </summary>
    public void Tap(Cell cell) => ShowResult(Session.Tap(cell, Environment.TickCount64));

    /// <summary>
    /// Keyboard Space or X: toggles a ✕ straight away.
    /// </summary>
    public void ToggleMark(Cell cell) => ShowResult(Session.ToggleMark(cell));

    /// <summary>
    /// Keyboard Enter: tries to plant straight away.
    /// </summary>
    public void Plant(Cell cell) => ShowResult(Session.Plant(cell));

    /// <summary>
    /// A press has become a drag.
    /// </summary>
    public void BeginDrag() => Session.BeginDrag();

    /// <summary>
    /// One cell of a drag, with a tick when it changes. Returns true if it changed.
    /// </summary>
    public bool DragOver(Cell cell) {
        if (!Session.DragOver(cell)) return false;

        _haptics.Mark();
        Refresh();
        return true;
    }

    /// <summary>
    /// The drag is over; it's saved once.
    /// </summary>
    public void EndDrag() {
        Session.EndDrag();
        Save();
    }

    /// <summary>
    /// While a hint is focused, a press or key on the garden only unfocuses it. Returns true if it did, so the page drops that press or key.
    /// </summary>
    public bool UnfocusHintIfFocused() {
        if (_session?.IsHintFocused != true) return false;

        Session.UnfocusHint();
        Refresh();
        return true;
    }

    // What a tap, key or applied hint did: a feel, a save, and the end screen if the garden is over.
    private void ShowResult(TapResult result) {
        if (result.Outcome == TapOutcome.Ignored) return;

        PlayHaptic(result.Outcome);
        Save();
        Refresh();

        if (result.EndedGarden) {
            ShowEndOfGarden();
        }
    }

    // A click for ✕, two pops for a plant, a knock for a mistake.
    private void PlayHaptic(TapOutcome outcome) {
        switch (outcome) {
            case TapOutcome.MarkToggled:
            case TapOutcome.Revealed:
            case TapOutcome.Raked:
                _haptics.Mark();
                break;
            case TapOutcome.Grew:
                _haptics.Grew();
                break;
            case TapOutcome.Wilted:
                _haptics.Wilted();
                break;
        }
    }
    #endregion

    #region Planting list
    /// <summary>
    /// Whether the planting list shows: always, except while the worm's note takes its place.
    /// </summary>
    public bool IsPlantingListShown => !IsHintOpen;

    /// <summary>
    /// "3 of 7 grown".
    /// </summary>
    public string PlantingCount => _session is null ? "" : $"{Session.Board.CountOf(CellState.Planted)} of {Session.Board.Size} grown";
    #endregion

    #region Worm's note
    /// <summary>
    /// The worm's hint, focused or not, or null.
    /// </summary>
    public WormHint? OpenHint => _session?.OpenHint;

    /// <summary>
    /// Whether the note is up.
    /// </summary>
    public bool IsHintOpen => OpenHint is not null;

    /// <summary>
    /// Whether the board is focused on the hint: dimmed, with preview marks. The note offers Apply and Hide.
    /// </summary>
    public bool IsHintFocused => _session?.IsHintFocused == true;

    /// <summary>
    /// Whether the note is up but the board is back to normal. The note offers Show and Close.
    /// </summary>
    public bool IsHintHidden => IsHintOpen && !IsHintFocused;

    /// <summary>
    /// What the worm says.
    /// </summary>
    public string HintMessage => OpenHint?.Message ?? "";

    // Makes what's left of the hint.
    [RelayCommand]
    private void ApplyHint() => ShowResult(Session.ApplyHint());

    [RelayCommand]
    private void HideHint() {
        Session.UnfocusHint();
        Refresh();
    }

    [RelayCommand]
    private void ShowHint() {
        Session.FocusHint();
        Refresh();
    }

    // Closing asks first: once it's closed, seeing a hint again takes another Worm.
    [RelayCommand]
    private async Task CloseHintAsync() {
        bool close = await _dialogs.ConfirmAsync(
            "Close the worm's note?",
            "To see the hint again, you'll need another Worm.",
            "Close",
            "Keep it");
        if (!close) return;

        Session.CloseHint();
        Refresh();
    }
    #endregion

    #region Tool shelf
    // Each tool shows its name and count (∞ with the dev option); a tool works when there's one left and the garden isn't over.
    public string SeedlingText => ToolText(ShedTool.Seedling);
    public string WormText => ToolText(ShedTool.Worm);
    public string WaterText => ToolText(ShedTool.Water);

    public string SeedlingDescription => ToolDescription(ShedTool.Seedling);
    public string WormDescription => ToolDescription(ShedTool.Worm);
    public string WaterDescription => ToolDescription(ShedTool.Water);

    // The Rake is unlimited, so it has no count.
    public string RakeText => RakeTool.ShelfLabel;
    public string RakeDescription => $"{RakeTool.Name}, unlimited";

    public bool CanUseSeedling => _session?.CanUse(ShedTool.Seedling) == true;
    public bool CanUseWater => _session?.CanUse(ShedTool.Water) == true;
    private bool CanUseWorm => _session?.CanUse(ShedTool.Worm) == true;
    private bool CanRake => _session?.CanRake == true;

    // The next step, focused on the board. With a hint already open, this focuses it again for free.
    [RelayCommand(CanExecute = nameof(CanUseWorm))]
    private void UseWorm() {
        var hint = Session.UseWorm();
        if (hint is null) {
            Info = "Your worm has nothing new to show.";
            return;
        }

        Save(); // The spent Worm is saved, so reopening the app doesn't refill it.
        Refresh();
        SemanticScreenReader.Announce(hint.Message);
    }

    // Grows one correct plant for free.
    [RelayCommand(CanExecute = nameof(CanUseSeedling))]
    private void UseSeedling() => ShowResult(Session.UseSeedling());

    // Reveals a few cells where nothing can grow. If logic can't prove any more, it says so and nothing is spent.
    [RelayCommand(CanExecute = nameof(CanUseWater))]
    private void UseWater() {
        var result = Session.UseWater();
        if (result.Outcome == TapOutcome.Ignored) {
            Info = "Every empty cell is already marked.";
            return;
        }

        ShowResult(result);
    }

    // Clears every ✕ the player placed, after asking: there's no undo. Revealed cells stay.
    [RelayCommand(CanExecute = nameof(CanRake))]
    private async Task RakeAsync() {
        string message = $"Every ✕ you placed is cleared. Cells the {WateringCanTool.Name} and the {WormHelperTool.Name} revealed stay, and so do your plants.";
        if (IsHintOpen) {
            message += " The worm's note closes too.";
        }

        bool rake = await _dialogs.ConfirmAsync("Rake the garden?", message, "Rake", "Keep my marks");
        if (!rake) return;

        ShowResult(Session.Rake());
    }

    // The button shows the short shelf label; the screen reader says the tool's full name.
    private string ToolText(ShedTool tool) =>
        _session is null ? tool.ShelfLabel() : $"{tool.ShelfLabel()}\n{(Session.UnlimitedTools ? "∞" : Session.Shed[tool].ToString())}";

    private string ToolDescription(ShedTool tool) =>
        _session is null ? tool.Name() : $"{tool.Name()}, {Session.Shed[tool]} left";

    // The end screen's cheers. Each kind of garden has a few wordings, picked at random,
    // and the last one shown is never picked again straight away, so the cheer stays fresh.
    private string? _lastCheer;

    // A grown garden that earned nothing still gets a cheer, a gentler one if it took a wilt or two.
    private string GardenCheer(Board board) => PickOne(board.Mistakes > 0
        ? [
            "A wilt or two along the way, but every bed is blooming now!",
            "Every gardener loses a sprout now and then. Look how this one turned out!",
            "A few bumps in the soil, and still a garden in full bloom!",
            "The wilts are already composting into next season. Lovely work!",
        ]
        : [
            "Every bed has its plant. Your garden is growing beautifully!",
            "All grown! The butterflies have already found it.",
            "Another garden in bloom! Nicely done.",
            "Look at that, every plant in its place!",
            "The garden is complete, and the sun is smiling on it!",
            "A garden well grown! The worms approve.",
            "Every seed found its spot. Lovely work!",
            "Bloom, bloom, bloom! What a garden.",
        ]);

    // A headline for how the garden was grown, then what joined the shed.
    private string RewardText(ShedReward reward) => $"{RewardHeadline(reward)} {RewardForShed(reward)}";

    private string RewardHeadline(ShedReward reward) => PickOne((reward.Tier, reward.Flawless) switch {
        (GardenTier.SuperHard, true) => [
            "A flawless Super hard garden! Not one wilt, not one tool. The whole garden is cheering for you.",
            "Super hard, and not a single wilt! That's master gardener work.",
            "Flawless and Super hard! Even the old oak is impressed.",
        ],
        (GardenTier.SuperHard, false) => [
            "You grew a Super hard garden! Every bed is in full bloom.",
            "A Super hard garden, grown! The bees can't stop buzzing about you.",
            "Super hard, and you saw it through! That's one tough garden, blooming.",
        ],
        (GardenTier.Hard, true) => [
            "A Hard garden, grown flawlessly! Not one wilt, not one tool.",
            "Hard and flawless! That garden never stood a chance.",
            "Not a single wilt in a Hard garden! Your green thumb is glowing.",
        ],
        (GardenTier.Hard, false) => [
            "You tamed a Hard garden! Look at it bloom.",
            "A Hard garden, grown! Your green thumb is showing.",
            "That Hard garden put up a fight, and you won!",
        ],
        _ => [
            "A flawless garden! Not one wilt, not one tool, all on your own.",
            "Flawless! Every plant grew right where you put it.",
            "Not one wilt, not one tool! The garden grew just for you.",
        ],
    });

    private static string RewardForShed(ShedReward reward) {
        if (reward.Added.Count == 0) {
            return "Your shed is full to the rafters, so nothing more fits. Use a tool or two to make room for the next reward.";
        }

        var kinds = reward.Added.Distinct().Order().ToArray();
        string added = kinds is [var tool]
            ? ToolArrives(tool, reward.Added.Count)
            : $"{Capitalized(JoinWithAnd(kinds.Select(kind => Amount(kind, reward.Added.Count(earned => earned == kind)))))} are tucked into your shed.";
        return reward.Missed > 0 ? $"{added} Your shed is bursting, so the rest stayed out in the garden." : added;
    }

    // "A Worm wriggles into your shed." "Two Seedlings sprout in your shed." "A shiny new Watering Can is left in your shed."
    private static string ToolArrives(ShedTool tool, int count) {
        bool one = count == 1;
        string amount = Capitalized(Amount(tool, count));
        return tool switch {
            ShedTool.Seedling => one ? $"A {tool.Name()} sprouts in your shed." : $"{amount} sprout in your shed.",
            ShedTool.Worm => one ? $"A {tool.Name()} wriggles into your shed." : $"{amount} wriggle into your shed.",
            _ => one ? $"A shiny new {tool.Name()} is left in your shed." : $"{Capitalized(NumberWord(count))} shiny new {tool.Name(count)} are left in your shed.",
        };
    }

    // "one Worm", "two Seedlings", "one Watering Can".
    private static string Amount(ShedTool tool, int count) => $"{NumberWord(count)} {tool.Name(count)}";

    private static string NumberWord(int count) => count switch {
        1 => "one",
        2 => "two",
        3 => "three",
        _ => count.ToString(),
    };

    // "A", "A and B", "A, B and C".
    private static string JoinWithAnd(IEnumerable<string> items) {
        var list = items.ToArray();
        return list.Length == 1 ? list[0] : $"{string.Join(", ", list[..^1])} and {list[^1]}";
    }

    private static string Capitalized(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    // A random option, never the cheer shown last time.
    private string PickOne(string[] options) {
        var fresh = options.Where(option => option != _lastCheer).ToArray();
        if (fresh.Length == 0) {
            fresh = options;
        }

        _lastCheer = fresh[Random.Shared.Next(fresh.Length)];
        return _lastCheer;
    }
    #endregion

    #region Journal
    /// <summary>
    /// The Journal's garden facts, e.g. "Garden 42 · 7 beds · 2 of 3 suns left · Hard".
    /// </summary>
    public string JournalFacts {
        get {
            if (_session is null) return "";

            var board = Session.Board;
            List<string> parts = [
                GardenName,
                $"{board.Size} beds",
                $"{board.SunsLeft} of {board.StartingSuns} suns left",
                .. Tags(),
            ];
            return string.Join(" · ", parts);
        }
    }

    // Opens the Journal sheet: from the Journal button, or the back gesture on the garden. Ignored while the game is loading.
    [RelayCommand]
    private Task OpenJournalAsync() => _session is null ? Task.CompletedTask : Shell.Current.GoToAsync(Routes.Journal);

    [RelayCommand]
    private Task KeepGardeningAsync() => CloseJournalAsync();

    // How to play and Settings open over the Journal, so closing them comes back to it.
    [RelayCommand]
    private Task OpenHowToPlayAsync() => Shell.Current.GoToAsync(Routes.HowToPlay);

    [RelayCommand]
    private Task OpenSettingsAsync() => Shell.Current.GoToAsync(Routes.Settings);

    // Closes the Journal and leaves the garden for Home. The garden's progress is already saved.
    [RelayCommand]
    private Task GoHomeAsync() => Shell.Current.GoToAsync("../..");

    private static Task CloseJournalAsync() => Shell.Current.GoToAsync("..");

#if DEBUG
    [RelayCommand]
    private async Task GoToLevelDevAsync() {
        await CloseJournalAsync();
        await GoToLevelAsync();
    }

    [RelayCommand]
    private async Task SkipLevelDevAsync() {
        await CloseJournalAsync();
        await JumpToLevelAsync(Session.Level + 1);
    }

    [RelayCommand]
    private async Task ToggleUnlimitedToolsDevAsync() {
        Session.UnlimitedTools = !Session.UnlimitedTools;
        Refresh();
        await CloseJournalAsync();
    }

    [RelayCommand]
    private async Task ToggleSolutionDevAsync() {
        ShowSolution = !ShowSolution;
        Refresh();
        await CloseJournalAsync();
    }

    // Dev: jumps straight to any level by number. The garden is grown off the main thread, since big or Super hard ones can take a moment.
    private async Task GoToLevelAsync() {
        string? answer = await _dialogs.PromptAsync(
            "Go to level",
            $"You're on Garden {Session.Level}. Which level?",
            accept: "Go",
            cancel: "Cancel",
            placeholder: "Level number",
            maxLength: 7,
            keyboard: Keyboard.Numeric);

        if (answer is null) return; // Cancel

        if (!int.TryParse(answer, out int level) || level < 1) {
            Info = $"\"{answer}\" isn't a level number.";
            return;
        }

        await JumpToLevelAsync(level);
    }
#endif
    #endregion
}
