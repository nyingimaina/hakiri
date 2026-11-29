using System.Text;
using Hakiri.Sidecar;

var options = SidecarOptions.Parse(args);
if (options.ShowHelp)
{
    Console.Error.WriteLine(SidecarOptions.Help);
    return 0;
}

if (options.ShowVersion)
{
    Console.Out.WriteLine($"hakiri {SidecarOptions.Version}");
    return 0;
}

if (options.ShowModels) return await ModelListing.WriteAsync(options, Console.Out);

SidecarLog.Level = options.LogLevel;

var input = new StreamReader(
    Console.OpenStandardInput(),
    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
    detectEncodingFromByteOrderMarks: false,
    bufferSize: 64 * 1024,
    leaveOpen: true);

var output = new StreamWriter(
    Console.OpenStandardOutput(),
    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
{
    AutoFlush = true,
    NewLine = "\n",
};

try
{
    var server = new SidecarServer(input, output, options);
    return await server.RunAsync();
}
catch (Exception ex)
{
    SidecarLog.Error(ex, "The sidecar crashed");
    return 1;
}
