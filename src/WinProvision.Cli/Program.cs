using System.Text;
using WinProvision.Cli.Runtime;

try
{
    Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
}
catch (IOException)
{
    // Console sem suporte a troca de codificação (ex.: redirecionado em alguns hosts). Segue com a padrão.
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

var executable = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "winprovision.exe");
var services = CliComposition.Create(AppContext.BaseDirectory, executable);

try
{
    var runner = new CliRunner(services, Console.Out, Console.Error);
    return await runner.RunAsync(args, cancellation.Token);
}
finally
{
    services.Packages.Dispose();
}
