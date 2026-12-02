// The setup window's background (fo_3105's Turkish one) has "800*600" and "1024*768" painted
// over the resolution buttons ini.json moves away. Those rows are covered with empty rows of
// the same window from further down.
static class SetupDialog {
    public const string Path = "data/main/DialogSetup.dds";
    const int Top = 64, Bottom = 92, From = 270, Left = 20, Right = 346;

    public static byte[] Build(byte[] dds) {
        var image = Dds.Decode(dds);
        if (image.Width != 512 || image.Height != 512)
            throw new InvalidDataException($"{Path} is {image.Width}x{image.Height}, not the 512x512 setup window");
        var pixels = (byte[])image.Pixels.Clone();
        for (var y = Top; y < Bottom; y++)
            Array.Copy(pixels, ((From + y - Top) * image.Width + Left) * 4, pixels, (y * image.Width + Left) * 4, (Right - Left) * 4);
        return ChannelButtons.WriteDds(image with { Pixels = pixels });
    }
}
