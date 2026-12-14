using SherpaOnnx;
using System.Security.Cryptography;
using System.Text.Json;

// One model per server. PocketSpeech serializes synthesis and word alignment.
internal sealed class LocalSpeech : IDisposable
{
    const int SampleRate = 24000;
    readonly Lazy<OfflineTts> engine = new(Load);

    static OfflineTts Load()
    {
        // The native libraries take narrow strings. The launcher uses the app directory
        // as the working directory so a Unicode path to the package is safe.
        string root = Path.GetRelativePath(Environment.CurrentDirectory, Path.Combine(AppContext.BaseDirectory, "speech"));
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(root, "weights.json")));
        string Model(string name)
        {
            var path = Path.Combine(root, name);
            // Validate every input before constructing the native engine. Invalid ONNX
            // models can terminate the host process inside the third-party runtime.
            using var file = File.OpenRead(path);
            if (hashes == null || !hashes.TryGetValue(name, out string? expected) ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(file)), expected, StringComparison.OrdinalIgnoreCase))
                throw new UserError("The built-in speech model is damaged. Extract the complete Echoes package.", 503);
            return path;
        }

        var config = new OfflineTtsConfig();
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 3);
        config.Model.Provider = "cpu";
        config.Model.Pocket.LmFlow = Model("lm_flow.int8.onnx");
        config.Model.Pocket.LmMain = Model("lm_main.int8.onnx");
        config.Model.Pocket.Encoder = Model("encoder.onnx");
        config.Model.Pocket.Decoder = Model("decoder.int8.onnx");
        config.Model.Pocket.TextConditioner = Model("text_conditioner.onnx");
        config.Model.Pocket.VocabJson = Model("vocab.json");
        config.Model.Pocket.TokenScoresJson = Model("token_scores.json");
        var tts = new OfflineTts(config);
        if (tts.SampleRate != SampleRate)
        {
            tts.Dispose();
            throw new UserError("The built-in Pocket TTS model could not be loaded.", 503);
        }
        return tts;
    }

    public async Task<bool> Available(CancellationToken ct)
    {
        try
        {
            await Task.Run(() => engine.Value, ct);
            return true;
        }
        catch (Exception e) when (e is UserError or IOException or UnauthorizedAccessException or JsonException
            or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    public Task<byte[]> Render(string line, float[] reference, CancellationToken ct) => Task.Run(() =>
    {
        var options = new OfflineTtsGenerationConfig
        {
            ReferenceAudio = reference,
            ReferenceSampleRate = SampleRate
        };
        var recording = engine.Value.GenerateWithConfig(line, options, (_, _, _, _) => ct.IsCancellationRequested ? 0 : 1);
        try
        {
            ct.ThrowIfCancellationRequested();
            if (recording.Handle == IntPtr.Zero || recording.SampleRate != SampleRate || recording.NumSamples is <= 0 or > 7_999_978)
                throw new UserError("Pocket TTS could not generate this line.", 503);
            return PcmWave(recording.Samples);
        }
        finally
        {
            recording.Dispose();
        }
    }, ct);

    static byte[] PcmWave(float[] samples)
    {
        int bytes = samples.Length * sizeof(short);
        var wave = new byte[44 + bytes];
        using var writer = new BinaryWriter(new MemoryStream(wave));
        writer.Write("RIFF"u8);
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(SampleRate);
        writer.Write(SampleRate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(bytes);
        foreach (var sample in samples)
            writer.Write((short)Math.Clamp(sample * 32768f, short.MinValue, short.MaxValue));
        return wave;
    }

    public void Dispose()
    {
        if (engine.IsValueCreated) engine.Value.Dispose();
    }
}
