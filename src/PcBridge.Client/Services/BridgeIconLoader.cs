using System.Drawing;
using System.Globalization;
using System.IO;
using System.Resources;

namespace PcBridge.Client.Services;

public static class BridgeIconLoader
{
    private const string IconResourceKey = "assets/pcbridge.ico";

    public static Icon Load()
    {
        var assembly = typeof(BridgeIconLoader).Assembly;
        var resourceManager = new ResourceManager($"{assembly.GetName().Name}.g", assembly);
        var resource = resourceManager.GetObject(IconResourceKey, CultureInfo.InvariantCulture);

        try
        {
            if (resource is not Stream stream)
            {
                throw new InvalidOperationException("PC Bridge 아이콘 리소스를 불러올 수 없습니다.");
            }

            using (stream)
            using (var sourceIcon = new Icon(stream, new Size(32, 32)))
            {
                return (Icon)sourceIcon.Clone();
            }
        }
        finally
        {
            resourceManager.ReleaseAllResources();
        }
    }
}
