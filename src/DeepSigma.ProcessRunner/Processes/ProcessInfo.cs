namespace DeepSigma.ProcessRunner.Processes;

/// <summary>
/// A snapshot of a running process. Unlike <see cref="System.Diagnostics.Process"/>, it holds no OS handle,
/// so there is nothing to dispose.
/// </summary>
/// <param name="Id">The process id.</param>
/// <param name="Name">The process name, without ".exe" on Windows.</param>
public sealed record ProcessInfo(int Id, string Name);
