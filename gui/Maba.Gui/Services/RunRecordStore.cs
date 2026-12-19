// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.IO;
using System.Text.Json;

namespace Maba.Gui.Services;

// The run records of this PC: runs.json beside the settings file, a JSON array with the newest
// record last. It holds one account's numbers, so it never leaves the profile folder.
public sealed class RunRecordStore
{
    public const int MaxRecords = 2000;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _path;
    private readonly object _gate = new();

    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(SettingsStore.FilePath)!, "runs.json");

    public RunRecordStore(string path) => _path = path;

    // Newest last. A missing or damaged file is an empty history, and so is one that cannot be
    // opened right now: there is nothing to show, and nothing is thrown away.
    public IReadOnlyList<RunRecord> Load()
    {
        lock (_gate)
        {
            try
            {
                return Read(out _);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return [];
            }
        }
    }

    // Throws when the file is there but cannot be opened right now: the history in it must not be
    // replaced by this one record.
    public void Append(RunRecord record)
    {
        lock (_gate)
        {
            var records = Read(out var damaged);
            if (damaged) SetAside();
            records.Add(record);
            Save(records);
        }
    }

    // Removes the records of one account; the ones without a UID stay. Returns how many went.
    // Throws when the file cannot be opened right now.
    public int DeleteAccount(long uid)
    {
        lock (_gate)
        {
            var records = Read(out _);
            var removed = records.RemoveAll(r => r.Uid == uid);
            if (removed > 0) Save(records);
            return removed;
        }
    }

    // Writes the newest MaxRecords of `records` through a temporary file, like the settings.
    internal void Save(IReadOnlyList<RunRecord> records)
    {
        lock (_gate)
        {
            var kept = records.Count > MaxRecords ? records.Skip(records.Count - MaxRecords).ToList() : records;
            if (Path.GetDirectoryName(_path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(kept, Options));
            File.Move(tmp, _path, overwrite: true);
        }
    }

    // Damaged content gives an empty list and says so. A file that cannot be opened is the
    // caller's to handle (IOException, UnauthorizedAccessException): what it holds is unknown.
    private List<RunRecord> Read(out bool damaged)
    {
        damaged = false;
        try
        {
            if (!File.Exists(_path)) return [];
            var records = JsonSerializer.Deserialize<List<RunRecord?>>(File.ReadAllText(_path));
            if (records?.OfType<RunRecord>().ToList() is { } list && list.All(WellFormed)) return list;
            damaged = true;
        }
        catch (Exception e) when (e is JsonException or FormatException or NotSupportedException)
        {
            damaged = true;
        }
        return [];
    }

    // JSON allows a null wherever the program writes a list or a text. A record like that comes
    // from an edit by hand, and the screens count on what the program writes.
    private static bool WellFormed(RunRecord record) =>
        record.Day is not null && record.ApUsed is not null && record.Tasks is not null &&
        record.Tasks.All(task => task is { Id: not null, Status: not null, Message: not null });

    // An unreadable file is kept beside the new one (one generation), so the next run is recorded
    // and nothing is deleted without a trace.
    private void SetAside()
    {
        var bad = Path.Combine(Path.GetDirectoryName(_path) ?? "", "runs.bad.json");
        try
        {
            File.Move(_path, bad, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It is overwritten by the save that follows.
        }
    }
}
