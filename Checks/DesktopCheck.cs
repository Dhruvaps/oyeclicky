using OyeClicky;

static class DesktopCheck
{
    public static async Task Run(bool calculatorInstalled)
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true")
            throw new InvalidOperationException("Use the disposable Windows CI runner");

        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(55));
        var token=timeout.Token;
        async Task Check(string request)
        {
            var command=Routine.Parse(request) ?? throw new InvalidOperationException("Command not recognized");
            var result=await WindowsTools.RunRoutine(command,0,token,measure:
                (stage,ms)=>Console.WriteLine($"Native routine {command.Action} {stage} {ms:F1} ms"));
            Console.WriteLine(result);
        }

        await Check("Open Windows File Explorer");
        if (calculatorInstalled) {
            await Check("Open Calculator");
            await Check("Open Calculator and calculate 245 × 36");
        }
        else {
            Console.WriteLine("Calculator skipped: Windows Calculator AppX package is absent");
            try {
                await Check("Switch to Calculator");
                throw new Exception("Switch unexpectedly succeeded without a Calculator window");
            } catch(InvalidOperationException ex) when(ex.Message.Contains("No open calculator window")) {
                Console.WriteLine("Missing window recovery verified");
            }
        }
        await Check("Open Notepad and type Hello Dhruva.");
        Console.WriteLine("Desktop routines verified");
    }
}
