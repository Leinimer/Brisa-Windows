using Velopack;
using System.Windows;

namespace Brisa.Windows;

public partial class App : System.Windows.Application
{
    public App()
    {
        // Deve ser executado antes da inicialização normal do WPF para processar
        // os argumentos especiais usados pelo instalador/atualizador Velopack.
        VelopackApp.Build().Run();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
