# FitGirl Launcher — TODO

Working list (completed items stay here for reference).

## Done

- [x] **Sort dropdown text color** (2026-09-27) — dropdown labels ("A–Z", "Recently added")
      were white-on-white. The app-wide implicit TextBlock style forces near-white
      Foreground onto the TextBlocks WPF generates inside ComboBox items, and it beats
      inherited values. Fixed by making the item text explicit TextBlocks with a local
      `Foreground="Black"` in `FitGirlLauncher\Views\LibraryView.xaml`.
- [x] **Game tile click behavior** (2026-09-27) — left click used to pop the context menu
      (`Tile_Click` in `FitGirlLauncher\Views\LibraryView.xaml.cs`). Left click now runs
      `OpenGameCommand` (detail page); the menu is right-click only.

- [x] **Root-level foreground refactor** (2026-11-29) — done as part of the UI redesign.
      The implicit TextBlock style is gone from `App.xaml`; text color/font are set on
      each window root (`MainWindow.xaml`, `WindowTheme.ApplyDark` for the code-built
      dialogs) and popups (ContextMenu, ToolTip) have their own dark templates. The sort
      ComboBox was replaced by a segmented control, so its local Foreground workaround
      is gone too. Original notes below for reference.

## Open

_(nothing open)_

## Reference: original refactor notes

- **Root-level foreground refactor (prevents future white-on-white text bugs)**
      The root cause of the dropdown bug is the app-wide implicit `TextBlock` style in
      `FitGirlLauncher\App.xaml` (sets `Foreground` to near-white `TextBrush` on *every*
      TextBlock). Any control that paints its own light background (more dropdowns,
      native dialogs, future ContextMenus) will hit the same invisible-text problem, and
      each one needs a local override.
      Suggested fix: remove the Foreground setter from the implicit style and set the
      text color once at the app root (e.g. on MainWindow) so it inherits down the dark
      UI; WPF popups are separate visual roots, so light-background controls inside them
      fall back to the default black automatically.
      Note: the implicit style also carries `FontFamily`/`FontSize` — decide whether to
      keep those in the style or move them to the root as well.
