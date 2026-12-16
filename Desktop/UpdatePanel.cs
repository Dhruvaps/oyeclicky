using Microsoft.UI.Xaml.Controls;
using System.Diagnostics;

sealed partial class Assistant
{
    const string UpdateScript="update-windows.ps1";
    static string UpdatePreference => Path.Combine(home,"stage-updates.txt");
    bool updating;

    StackPanel UpdateControls()
    {
        var indicator=new TextBlock{TextWrapping=Microsoft.UI.Xaml.TextWrapping.Wrap};
        var check=new Button{Content="Check and stage a published update"};
        var auto=new CheckBox{Content="Automatically stage verified GitHub releases on launch"};
        bool installed=File.Exists(Path.Combine(AppContext.BaseDirectory,".oyeclicky-install")) &&
            File.Exists(Path.Combine(AppContext.BaseDirectory,UpdateScript));
        check.IsEnabled=auto.IsEnabled=installed;
        if(!installed) indicator.Text="Run the included installer to enable updates.";
        if(installed) {
            try { auto.IsChecked=File.Exists(UpdatePreference) && File.ReadAllText(UpdatePreference)=="enabled"; }
            catch(IOException) { }
        }
        check.Click+=async (_,_)=>await StageUpdate(indicator,check);
        auto.Click+=(_,_)=>{
            try {
                Directory.CreateDirectory(home);
                File.WriteAllText(UpdatePreference,auto.IsChecked==true?"enabled":"disabled");
            } catch(IOException) { indicator.Text="The update preference could not be saved."; }
        };
        var controls=new StackPanel{Spacing=4,Children={check,auto,indicator}};
        // An expandable settings panel may be lazy. Start the opt-in check on the window dispatcher.
        if(installed && auto.IsChecked==true)
            response.DispatcherQueue.TryEnqueue(async ()=>await StageUpdate(indicator,check));
        return controls;
    }

    async Task StageUpdate(TextBlock indicator,Button check)
    {
        if(updating || closed) return;
        updating=true;
        check.IsEnabled=false;
        indicator.Text="Checking the OyeClicky GitHub releases…";
        try {
            var executable=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
            var start=new ProcessStartInfo(executable) {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
            };
            foreach(string argument in new[]{"-NoLogo","-NoProfile","-NonInteractive","-File",
                Path.Combine(AppContext.BaseDirectory,UpdateScript)}) start.ArgumentList.Add(argument);
            using var process=Process.Start(start) ?? throw new IOException("Windows PowerShell failed to start.");
            using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(4));
            using var cancellation=limit.Token.Register(()=>{
                try { if(!process.HasExited) process.Kill(true); }
                catch(InvalidOperationException) {}
            });
            var output=process.StandardOutput.ReadToEndAsync(limit.Token);
            var errors=process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            await errors;
            string message=(await output).Trim();
            if(!closed) indicator.Text=process.ExitCode==0?message:
                "Update staging failed. Your installed release is still available.";
        } catch (Exception) {
            if(!closed) indicator.Text="Update staging could not complete. Your installed release is still available.";
        } finally {
            updating=false;
            if(!closed) check.IsEnabled=true;
        }
    }
}
