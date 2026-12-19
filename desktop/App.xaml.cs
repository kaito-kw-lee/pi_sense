using System.Windows;
namespace PiSense;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if(e.Args.Length==2 && e.Args[0]=="--render-test"){
            try{
                var test=new MainWindow();
                test.RenderTest(e.Args[1]);
                Shutdown(0);
            }catch(System.Exception ex){
                System.IO.File.WriteAllText(System.IO.Path.Combine(e.Args[1],"error.txt"),ex.ToString());
                Shutdown(1);
            }
            return;
        }
        new MainWindow().Show();
    }
}
