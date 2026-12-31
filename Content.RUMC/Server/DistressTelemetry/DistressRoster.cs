using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Server._RuMC14.DistressTelemetry;

// CMU14: player identifiers never leave the game process in the telemetry stream.
internal sealed record DistressParticipant(string Key, string Side, string Role, int Ticks, bool Opening);
internal sealed record DistressExperiment(string Name, string Arm)
{
    internal static DistressExperiment? Parse(string name, string arm)
        => name.Length is > 0 and <= 48 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
            && arm is "control" or "trial" ? new(name, arm) : null;
}

internal sealed record DistressDetail(
    DateTime StartedAt, DistressExperiment? Experiment, DistressParticipant[]? Participants,
    DistressCombat Combat, DistressField Field);

internal sealed class DistressRoster(byte[] secret)
{
    internal static readonly ResPath KeyPath = new("/rucm-distress.key");
    private const int MaxEntries = 2048;
    private readonly Dictionary<(string Key, string Side, string Role), DistressParticipant> _rows = new();
    private readonly HashSet<string> _seen = new();
    private int _minute = -1;
    private bool _incomplete;

    // UserData persists across releases. Do not silently rotate a damaged key or
    // fall back to an unkeyed hash. An unavailable roster leaves other metrics usable.
    internal static byte[] LoadKey(IWritableDirProvider data)
    {
        if (data.Exists(KeyPath))
        {
            using var input = data.Open(KeyPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var bytes = new byte[32];
            input.ReadExactly(bytes);
            if (input.ReadByte() != -1 || bytes.All(b => b == 0))
                throw new InvalidDataException("Invalid Distress Signal key.");
            return bytes;
        }

        using var output = data.Open(KeyPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        if (!OperatingSystem.IsWindows() && output is FileStream file)
            File.SetUnixFileMode(file.SafeFileHandle, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var key = RandomNumberGenerator.GetBytes(32);
        output.Write(key);
        return key;
    }

    internal void Observe(int seconds, Guid account, LoginType auth, string side, string role)
    {
        if (_incomplete || auth != LoginType.LoggedIn || account == Guid.Empty)
            return;

        if (seconds / 60 != _minute)
        {
            _minute = seconds / 60;
            _seen.Clear();
        }

        var key = Convert.ToHexString(HMACSHA256.HashData(secret, account.ToByteArray()).AsSpan(0, 16));
        if (!_seen.Add(key))
            return;

        var index = (key, side, role);
        if (!_rows.TryGetValue(index, out var previous) && _rows.Count >= MaxEntries)
        {
            _incomplete = true;
            return;
        }

        _rows[index] = new(key, side, role, (previous?.Ticks ?? 0) + 1, _minute == 5 || previous?.Opening == true);
    }

    internal DistressParticipant[]? Freeze() => _incomplete ? null : _rows.Values.ToArray();
}
