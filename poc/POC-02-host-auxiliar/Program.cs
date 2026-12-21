using System.Diagnostics;
using System.Globalization;
using DuckDB.NET.Data;
using Poc02;

if (args is ["--host", { } pipe])
{
    return await Host.RunAsync(pipe).ConfigureAwait(false);
}

if (args is ["--parent-child"])
{
    // Modo do teste de órfão: inicia um host, imprime o pid e fica esperando ser morto.
    using var child = await HostClient.StartAsync().ConfigureAwait(false);
    Console.WriteLine(child.Pid.ToString(CultureInfo.InvariantCulture));
    await Task.Delay(Timeout.Infinite).ConfigureAwait(false);
}

return await Scenarios.RunAllAsync(args is ["--only", { } only] ? only : null).ConfigureAwait(false);
