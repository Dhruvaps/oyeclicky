using Microsoft.UI.Xaml.Controls;
using OyeClicky;
using System.Reflection;
using Windows.Storage;
using Windows.Storage.Pickers;

sealed partial class Assistant
{
    static readonly DiagnosticJournal journal = new(Path.Combine(home,"diagnostics.jsonl"));
    string? recentTranscript;

    static void LogEvent(JournalEvent kind,long elapsedMs=0,int detail=0,int extra=0) =>
        journal.Write(kind,elapsedMs,detail,extra);

    StackPanel DiagnosticsControls()
    {
        var button=new Button{Content="Export diagnostics"};
        var includeTranscript=new CheckBox{Content="Include last recognized transcript"};
        button.Click+=async (_,_)=>{
            try {
                var picker=new FileSavePicker{SuggestedFileName="OyeClicky-diagnostics"};
                picker.FileTypeChoices.Add("Text report",new List<string>{".txt"});
                WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(panel!));
                var file=await picker.PickSaveFileAsync();
                if (file==null) return;
                var version=typeof(Assistant).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
                LogEvent(JournalEvent.Exported);
                string report=journal.Export(version);
                if(includeTranscript.IsChecked==true && recentTranscript is { } transcript)
                    report+=$"\nRaw transcript\n{transcript}\nNormalized transcript\n{transcript.Trim()}\n";
                includeTranscript.IsChecked=false;
                await FileIO.WriteTextAsync(file,report);
                if(!closed) aiStatus.Text="Redacted diagnostics saved";
            } catch(Exception ex) {
                if(!closed) aiStatus.Text=$"Diagnostics export failed ({ex.HResult:X8})";
            }
        };
        return new StackPanel{Children={includeTranscript,button}};
    }
}
