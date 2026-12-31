// ReSharper disable AutoPropertyCanBeMadeGetOnly.Global
// ReSharper disable ClassNeverInstantiated.Global
// ReSharper disable MemberCanBeProtected.Global
// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedAutoPropertyAccessor.Global
namespace CpuPower;

using System;

using LibreHardwareMonitor.Hardware;

using Smart.CommandLine.Hosting;

public sealed class RootCommandHandler : ICommandHandler
{
    [Option<int>("--loop", "-l", Description = "Loop count", DefaultValue = 10)]
    public int Loop { get; set; }

    [Option<int>("--interval", "-i", Description = "Interval in milliseconds", DefaultValue = 1000)]
    public int Interval { get; set; }

    [Option("--progress", "-p", Description = "Show progress")]
    public bool Progress { get; set; }

    public async ValueTask ExecuteAsync(CommandContext context)
    {
        if (Loop < 1)
        {
            await Console.Error.WriteLineAsync($"Loop must be 1 or more. loop=[{Loop}]");
            context.ExitCode = 1;
            return;
        }

        if (Interval < 1)
        {
            await Console.Error.WriteLineAsync($"Interval must be 1 or more. interval=[{Interval}]");
            context.ExitCode = 1;
            return;
        }

        if (!Environment.IsPrivilegedProcess)
        {
            await Console.Error.WriteLineAsync("Administrator privileges are required.");
            context.ExitCode = 1;
            return;
        }

        var table = new float?[Loop];

        var visitor = new UpdateVisitor();
        var computer = new Computer
        {
            IsCpuEnabled = true
        };
        computer.Open();
        try
        {
            computer.Accept(visitor);

            var cpu = computer.Hardware.SelectMany(EnumerableHardware).FirstOrDefault(static x => x.HardwareType == HardwareType.Cpu);
            if (cpu is null)
            {
                await Console.Error.WriteLineAsync("CPU hardware not found.");
                context.ExitCode = 1;
                return;
            }

            Console.WriteLine(cpu.Name);

            for (var i = 0; i < Loop; i++)
            {
                await Task.Delay(Interval, context.CancellationToken);

                computer.Accept(visitor);
                var sensor = EnumerableSensors(cpu)
                    .Where(static x => x.SensorType == SensorType.Power)
                    .FirstOrDefault(static x => x.Name.Contains("Package", StringComparison.OrdinalIgnoreCase));
                table[i] = sensor?.Value;

                if (Progress)
                {
                    Console.WriteLine($"{DateTime.Now:HH:mm:ss}: {table[i]:F2}");
                }
            }

            if (Array.TrueForAll(table, static x => x is null))
            {
                await Console.Error.WriteLineAsync("Package power sensor not found.");
                context.ExitCode = 1;
                return;
            }

            Console.WriteLine($"Min: {table.Min():F2}");
            Console.WriteLine($"Max: {table.Max():F2}");
            Console.WriteLine($"Avg: {table.Average():F2}");
        }
        finally
        {
            computer.Close();
        }
    }

    private static IEnumerable<IHardware> EnumerableHardware(IHardware hardware)
    {
        yield return hardware;

        foreach (var subHardware in hardware.SubHardware)
        {
            yield return subHardware;
        }
    }

    private static IEnumerable<ISensor> EnumerableSensors(IHardware hardware)
    {
        foreach (var subHardware in hardware.SubHardware)
        {
            foreach (var sensor in EnumerableSensors(subHardware))
            {
                yield return sensor;
            }
        }

        foreach (var sensor in hardware.Sensors)
        {
            yield return sensor;
        }
    }
}
