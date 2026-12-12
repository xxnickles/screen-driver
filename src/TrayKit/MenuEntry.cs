namespace TrayKit;

public closed record MenuEntry;

/// <summary>Bold, non-clickable header.</summary>
public sealed record MenuTitle(string Label) : MenuEntry;

public sealed record MenuItem(string Label, Action OnClick, bool Enabled = true, ThemeIcon? Icon = null) : MenuEntry;

public sealed record CheckItem(string Label, bool Checked, Action OnClick, bool Enabled = true) : MenuEntry;

public sealed record SubMenu(string Label, IReadOnlyList<MenuEntry> Items) : MenuEntry;

public sealed record Separator : MenuEntry;
