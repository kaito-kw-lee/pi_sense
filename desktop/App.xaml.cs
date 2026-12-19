using System.Windows;
namespace PiSense;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if(e.Args.Length is 2 or 3 && e.Args[0]=="--render-test"){
            System.IO.Directory.CreateDirectory(e.Args[1]);
            try{
                var folder=System.IO.Directory.CreateTempSubdirectory("PiSense-render-");
                try{
                    var test=new MainWindow(System.IO.Path.Combine(folder.FullName,"Presets"), e.Args.Length == 3 ? e.Args[2] : "en");
#if DEBUG
                    test.CheckPresets(System.IO.Path.Combine(folder.FullName, "Presets"));
                    test.CheckControllerModes();
#endif
                    test.RenderTest(e.Args[1]);
                }finally{folder.Delete(true);}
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
