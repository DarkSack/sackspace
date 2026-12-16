using System.IO;
using System.Windows;
using System.Xml.Linq;
using Microsoft.Win32;
using SackSpace.Services;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace SackSpace.Shell;

/// <summary>
/// Windows notifications. The tray icon's balloons are lost without a trace while Windows is in quiet time;
/// these wait in the notification centre. An app without a package only needs its name and icon in the registry
/// (the uninstaller removes them).
/// </summary>
public static class Toasts
{
    private const string Id = "DarkSack.SackSpace";

    /// <returns>False if Windows did not take it.</returns>
    public static bool Show(string title, string text, string dataFolder)
    {
        try
        {
            var icon = Path.Combine(dataFolder, "aviso.png");
            if (!File.Exists(icon))
            {
                using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/sackspace.ico"))!.Stream;
                using var source = new System.Drawing.Icon(stream, 48, 48);
                using var bitmap = source.ToBitmap();
                bitmap.Save(icon, System.Drawing.Imaging.ImageFormat.Png);
            }
            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + Id))
            {
                key.SetValue("DisplayName", "SackSpace");
                key.SetValue("IconUri", icon);
            }
            var xml = new XmlDocument();
            xml.LoadXml(new XElement("toast", new XElement("visual", new XElement("binding", new XAttribute("template", "ToastGeneric"),
                new XElement("text", title), new XElement("text", text)))).ToString());
            ToastNotificationManager.CreateToastNotifier(Id).Show(new ToastNotification(xml));
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("Windows no aceptó la notificación; se usa el globo del icono", ex);
            return false;
        }
    }
}
