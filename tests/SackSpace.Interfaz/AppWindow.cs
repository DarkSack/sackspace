using System.Drawing;
using System.IO;
using Forms = System.Windows.Forms;

namespace SackSpace.Interfaz;

/// <summary>
/// An ordinary app window: --ventana TITLE [X Y [FILE]], or --ventana TITLE completa for one that fills the screen.
/// With a file, pressing on it starts dragging that file.
/// </summary>
internal sealed class AppWindow : Forms.Form
{
    public AppWindow(string[] args)
    {
        Text = args.Length > 1 ? args[1] : Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "AppB" ? "App B" : "Nueva";
        StartPosition = Forms.FormStartPosition.Manual;
        BackColor = Color.SteelBlue;
        Bounds = new Rectangle(1150, 420, 420, 260);
        if (args is [_, _, "completa"])
        {
            FormBorderStyle = Forms.FormBorderStyle.None;
            Bounds = Forms.Screen.PrimaryScreen!.Bounds;
            Shown += (_, _) => Activate();
        }
        else if (args.Length >= 4) Location = new Point(int.Parse(args[2]), int.Parse(args[3]));
        if (args.Length == 5) MouseDown += (_, _) => DoDragDrop(new Forms.DataObject(Forms.DataFormats.FileDrop, new[] { args[4] }), Forms.DragDropEffects.Copy);
    }
}
