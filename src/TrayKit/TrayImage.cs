namespace TrayKit;

public closed record TrayImage;

public sealed record ThemeIcon(string Name) : TrayImage;

/// <summary>An SVG file; all custom icons must share one folder, ideally named <c>icons</c>.</summary>
public sealed record CustomIcon(string SvgPath) : TrayImage;
