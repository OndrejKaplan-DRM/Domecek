using CsDoom.Desktop;

// CsDoom – desktop entry point.
//   CsDoom.exe [-iwad file.wad] [-file pwad.wad] [-warp E1M1] [-skill 1..5] [-scale 1..4] [-window 1280x960]
try
{
    var options = Options.Parse(args);
    using var app = new DesktopApp(options);
    app.Run();
    return 0;
}
catch (Exception e) when (e is FileNotFoundException or InvalidDataException or ArgumentException)
{
    Fatal.Show(e.Message);
    return 1;
}
