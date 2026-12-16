using OyeClicky;

static class DesktopCheck
{
    public static async Task Run()
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true")
            throw new InvalidOperationException("Use the disposable Windows CI runner");

        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(55));
        var token=timeout.Token;
        async Task Check(string request)
        {
            var command=Routine.Parse(request) ?? throw new InvalidOperationException("Command not recognized");
            var result=await WindowsTools.RunRoutine(command,0,token);
            Console.WriteLine(result);
        }

        await Check("Open Windows File Explorer");
        await Check("Open Calculator");
        await Check("Open Notepad and type Hello Dhruva.");
        Console.WriteLine("Desktop routines verified");
    }
}
