namespace Fetih.Network.Packets;

using System.Text;

// Text the client shows or sends: Windows-1254, the code page ini/CodePage.ini gives the
// client, so Turkish letters (ı, ş, ğ) survive. Each byte is still one character.
public static class ClientText
{
    public static readonly Encoding Encoding = Create();

    private static Encoding Create()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1254);
    }
}
