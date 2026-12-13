using Domecek.Desktop;

// Domeček – desktop entry point.
//   Domecek.exe [-iwad file.wad] [-file pwad.wad] [-warp E1M1] [-skill 1..5] [-window 1600x900] [-fps]
try
{
    var options = Options.Parse(args);
    using var app = new DesktopApp(options);
    app.Run();
    return 0;
}
catch (Exception e) when (e is FileNotFoundException or InvalidDataException or ArgumentException or InvalidOperationException)
{
    Fatal.Show(e.Message);
    return 1;
}
