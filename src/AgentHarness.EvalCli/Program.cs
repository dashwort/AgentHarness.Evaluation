using AgentHarness.EvalCli.Configuration;
using AgentHarness.EvalCli.Hosting;
using System.Globalization;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        using var cancellation = new CancellationTokenSource();

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;

            cancellation.Cancel();
        };

        try
        {
            var (options, words) = Options.Parse(args);

            var application = new CliApplication(options, words);

            int exitCode = await application.Run(cancellation.Token);

            return exitCode;
        }
        catch (OperationCanceledException)
        {
            return 130;
        }
        catch (Exception ex)
        {
            bool evaluationError = ex is InvalidDataException;

            string message = ex.GetType().Name;

            if (evaluationError || ex is ArgumentException or InvalidOperationException)
            {
                message = ex.Message;
            }

            Console.Error.WriteLine(message);

            return 2;
        }
    }
}
