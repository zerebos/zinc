using System.IO.Pipes;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Zinc.Cli;

/// <summary>zn: reads the command line, sends one request to the running Zinc, prints the answer.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var parsed = CliCommandLine.Parse(args);
        if (parsed.Help is { } help)
        {
            Console.Out.Write(help);
            return CliExit.Done;
        }

        if (parsed.Request is not { } request)
        {
            Console.Error.WriteLine(parsed.Error);
            return CliExit.Usage;
        }

        if (int.TryParse(Environment.GetEnvironmentVariable(CliPipe.TerminalVariable), out var caller))
        {
            request.Caller = caller;
        }

        if (CliCommandLine.SendsStdin(request))
        {
            // Sent as is, with no escapes, because a file's backslashes are its own.
            Console.InputEncoding = new UTF8Encoding(false);
            request.Text = Console.In.ReadToEnd();
        }

        if (request.Cwd is { } cwd)
        {
            // Relative to where zn runs. From WSL that's a \\wsl.localhost\… path, which Zinc maps back.
            request.Cwd = Path.GetFullPath(cwd);
        }

        var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
        if (Send(request, out var connectionError) is not { } reply)
        {
            if (request.Cmd == "version")
            {
                Console.Out.WriteLine($"zn {version}");
            }

            Console.Error.WriteLine(connectionError);
            return CliExit.NotRunning;
        }

        if (!reply.Ok)
        {
            Console.Error.WriteLine(reply.Error ?? "Zinc couldn't run the command. Check the debug log in Settings > Advanced > Troubleshooting.");
            return CliProtocol.ExitCodeFor(reply);
        }

        if (reply.Target is { } target)
        {
            Console.Error.WriteLine($"({target})");
        }

        switch (request.Cmd)
        {
            case "version" when parsed.Json:
                Console.Out.WriteLine(JsonSerializer.Serialize(new CliReply { Ok = true, Version = reply.Version },
                    CliJsonIndented.Default.CliReply));
                break;
            case "version":
                Console.Out.WriteLine($"zn {version}");
                Console.Out.WriteLine($"Zinc {reply.Version}");
                break;
            case "list" or "window list" or "workspace list" or "pane list" or "terminal list" when reply.Tree is { } tree:
                var shown = CliText.Filter(tree, request);
                Console.Out.Write(parsed.Json
                    ? JsonSerializer.Serialize(shown, CliJsonIndented.Default.CliTree) + Environment.NewLine
                    : CliText.List(shown, request.Cmd.Split(' ')[0] is var level && level != "list" ? level : "",
                        Console.IsOutputRedirected ? null : 40)); // whole when piped on
                break;
            case "terminal read":
                Console.Out.Write(reply.Text ?? "");
                Console.Out.WriteLine();
                break;
            default:
                if (reply.Id is { } id)
                {
                    Console.Out.WriteLine(id);
                }

                break;
        }

        return CliExit.Done;
    }

    /// <summary>The request's answer, or null when no Zinc answers.</summary>
    private static CliReply? Send(CliRequest request, out string? connectionError)
    {
        connectionError = null;
        var connected = false;
        if (CliPipe.Find() is not { } name)
        {
            connectionError = CliPipe.ConnectionError(connected);
            return null;
        }

        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
            connected = true;
            var utf8 = new UTF8Encoding(false);
            using var writer = new StreamWriter(pipe, utf8, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
            using var reader = new StreamReader(pipe, utf8, false, leaveOpen: true);
            writer.WriteLine(CliProtocol.Write(request));
            // No time limit, because a close may wait on your answer to "a command is still running".
            if (reader.ReadLine() is { } line)
            {
                return CliProtocol.ReadReply(line) ?? Garbled();
            }

            connectionError = CliPipe.ConnectionError(connected);
            return null;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            connectionError = CliPipe.ConnectionError(connected, ex);
            return null;
        }
    }

    private static CliReply Garbled() => CliReply.Fail(CliCodes.Failed, $"Couldn't read the response from Zinc.{Environment.NewLine}Check that zn and Zinc are up to date.");
}
