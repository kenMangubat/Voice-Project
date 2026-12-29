using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Clarity.Core;
using Microsoft.Data.Sqlite;

namespace Clarity.Speech;

public record Reading(string Language, string Voice, string Text);
public record Measures(double Seconds, double SpeechSeconds, double Snr, double Lufs, double Pitch,
    double Tilt, double SyllablesPerSecond);
public record Take(long Id, Guid Session, DateTimeOffset Recorded, Reading Prompt, Measures Levels)
{
    public string Label => $"{Prompt.Language} · {Prompt.Voice} · {Recorded.LocalDateTime:g} · {Levels.Seconds:F1} s";
    public string Detail => $"{Levels.Lufs:F1} LUFS   ·   Pitch {Levels.Pitch:F0} Hz   ·   Signal over noise {Levels.Snr:F0} dB   ·   Tilt {Levels.Tilt:F1} dB   ·   ~{Levels.SyllablesPerSecond:F1} syllables/s";
}

public sealed class StudioStore : IDisposable
{
    private readonly SqliteConnection _db;
    static StudioStore() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());

    public StudioStore(ClarityPaths paths)
    {
        var folder = Path.Combine(paths.UserDataDir, "default", "recordings");
        Directory.CreateDirectory(folder);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "clarity.db"),
            Pooling = false
        }.ToString());
        _db.Open();
        using var init = _db.CreateCommand();
        init.CommandText = """
            PRAGMA secure_delete=ON;
            PRAGMA temp_store=MEMORY;
            CREATE TABLE IF NOT EXISTS takes(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                info BLOB NOT NULL, speaker BLOB NOT NULL, audio BLOB NOT NULL);
            """;
        init.ExecuteNonQuery();
    }

    // Keep voice data out of SQLite pages, including rollback journals, until encrypted.
    private static byte[] Seal(byte[] data)
    {
        try { return ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser); }
        finally { CryptographicOperations.ZeroMemory(data); }
    }
    private static byte[] Open(byte[] data) =>
        ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);

    public List<Take> List()
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT id,info FROM takes ORDER BY id DESC";
        using var rows = cmd.ExecuteReader();
        var result = new List<Take>();
        while (rows.Read())
        {
            var data = Open((byte[])rows[1]);
            try { result.Add(JsonSerializer.Deserialize<Take>(data)! with { Id = rows.GetInt64(0) }); }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
        return result;
    }

    public float[]? Enrollment()
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT speaker FROM takes ORDER BY id LIMIT 1";
        if (cmd.ExecuteScalar() is not byte[] blob) return null;
        var bytes = Open(blob);
        try { return MemoryMarshal.Cast<byte, float>(bytes).ToArray(); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public byte[] Playback(long id)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT audio FROM takes WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", id);
        return Open(cmd.ExecuteScalar() as byte[] ?? throw new InvalidOperationException("Recording missing."));
    }

    public void Save(Guid session, Reading prompt, Analysis result, float[] samples, long? replace = null)
    {
        if (!result.Accepted || samples.Length == 0) throw new InvalidOperationException("Take rejected.");
        var pcm = new byte[2 * samples.Length];
        var values = MemoryMarshal.Cast<byte, short>(pcm.AsSpan());
        for (int i = 0; i < samples.Length; i++)
            values[i] = (short)Math.Round(Math.Clamp(samples[i], -1, 1) * short.MaxValue);

        using var tx = _db.BeginTransaction();
        using var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO takes(info,speaker,audio) VALUES($info,$speaker,$audio)";
        cmd.Parameters.AddWithValue("$audio", Seal(pcm));
        cmd.Parameters.AddWithValue("$speaker", Seal(MemoryMarshal.AsBytes(result.Embedding.AsSpan()).ToArray()));
        var take = new Take(0, session, DateTimeOffset.Now, prompt, result.Levels!);
        cmd.Parameters.AddWithValue("$info", Seal(JsonSerializer.SerializeToUtf8Bytes(take)));
        cmd.ExecuteNonQuery();
        if (replace.HasValue) Remove(replace.Value, tx);
        tx.Commit();
    }

    public void Delete(long id) => Remove(id, null);
    private void Remove(long id, SqliteTransaction? tx)
    {
        using var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM takes WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", id);
        if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Recording missing.");
    }
    public void Dispose() => _db.Dispose();
}
