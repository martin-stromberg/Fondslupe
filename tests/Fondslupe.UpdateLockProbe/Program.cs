// The probe targets the same supported Windows/Linux service matrix as the updater lock.
#pragma warning disable CA1416

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Fondslupe.UpdateLockProbe <lock-path>");
    return 2;
}

try
{
    var directory = Path.GetDirectoryName(Path.GetFullPath(args[0]));
    if (!string.IsNullOrWhiteSpace(directory))
    {
        Directory.CreateDirectory(directory);
    }

    using var stream = new FileStream(args[0], FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
    if (stream.Length == 0)
    {
        stream.WriteByte(0);
        stream.Flush();
    }

    stream.Lock(0, 1);
    Console.WriteLine("LOCKED");
    Console.Out.Flush();
    Console.In.ReadLine();
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
    return 1;
}
