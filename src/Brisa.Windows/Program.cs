using Velopack;

namespace Brisa.Windows;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Velopack must process install/update/uninstall hooks before WPF starts.
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
