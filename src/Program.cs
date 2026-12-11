using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class Program
{
    public static int Main(string[] args)
    {
        string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
        try
        {
            switch (cmd)
            {
                case "list": List(); return 0;
                case "render": return Render(args.Skip(1).ToArray());
                case "stats": foreach (string f in args.Skip(1)) Stats(f); return 0;
                case "example": Example(args.Length > 1 ? args[1] : "custom_powerup.wav"); return 0;
                default: Help(); return cmd == "help" || cmd == "--help" || cmd == "-h" ? 0 : 1;
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("Error: " + e.Message);
            return 1;
        }
    }

    private static void Help()
    {
        Console.WriteLine("procaudio: procedural sound effects, ambience and music for games");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  procaudio list                         list every sound it can make");
        Console.WriteLine("  procaudio render [out] [--only a,b]    render sounds as 44.1 kHz stereo WAV (default folder: out)");
        Console.WriteLine("  procaudio stats <file.wav> [...]       loudness, peak and low end of WAV files");
        Console.WriteLine("  procaudio example [file.wav]           render the custom sound from the README");
    }

    private static void List()
    {
        Console.WriteLine("Sound effects:");
        foreach (var s in Synth.Sfx()) Console.WriteLine("  " + s.Key);
        Console.WriteLine("Ambience loops:");
        foreach (var a in Synth.Ambiences()) Console.WriteLine("  " + a.Key);
        Console.WriteLine("Music loops:");
        foreach (var m in Synth.Songs()) Console.WriteLine("  " + m.name);
    }

    private static int Render(string[] args)
    {
        string outDir = "out";
        HashSet<string> only = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--only" && i + 1 < args.Length) only = new HashSet<string>(args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            else outDir = args[i];
        }

        int count = 0;
        string sfxDir = Path.Combine(outDir, "sfx"), ambDir = Path.Combine(outDir, "ambience"), musicDir = Path.Combine(outDir, "music");

        foreach (var s in Synth.Sfx())
        {
            if (only != null && !only.Contains(s.Key)) continue;
            Directory.CreateDirectory(sfxDir);
            Synth.Seed(s.Key);
            Synth.Buf b = s.Value();
            Synth.Normalize(b, 0.85f);
            Save(Path.Combine(sfxDir, s.Key + ".wav"), b, ref count);
        }

        foreach (var a in Synth.Ambiences())
        {
            if (only != null && !only.Contains(a.Key)) continue;
            Directory.CreateDirectory(ambDir);
            Synth.Seed(a.Key);
            Synth.Buf b = a.Value();
            Synth.Normalize(b, 0.6f);
            Save(Path.Combine(ambDir, a.Key + ".wav"), b, ref count);
        }

        foreach (Synth.Song m in Synth.Songs())
        {
            if (only != null && !only.Contains(m.name)) continue;
            Directory.CreateDirectory(musicDir);
            Synth.Seed(m.name);
            Synth.Buf b = Synth.RenderSong(m);
            Synth.Normalize(b, 0.7f);
            Save(Path.Combine(musicDir, m.name + ".wav"), b, ref count);
        }

        if (count == 0)
        {
            Console.Error.WriteLine("Nothing rendered. Run 'procaudio list' to see the sound names.");
            return 1;
        }
        Console.WriteLine(count + " file(s) written to " + Path.GetFullPath(outDir));
        return 0;
    }

    private static void Save(string path, Synth.Buf b, ref int count)
    {
        Synth.WriteWav(path, b);
        count++;
        Console.WriteLine("  " + path + "  (" + (b.Length / (float)Synth.SR).ToString("0.0") + " s)");
    }

    private static void Example(string path)
    {
        Synth.Seed("custom_powerup");
        var b = new Synth.Buf(1.6f);
        float[] notes = { 0, 4, 7, 12 };
        for (int i = 0; i < notes.Length; i++)
            Synth.Bell(b, i * 0.07f, 1.2f, Synth.Note(notes[i] + 3), 0.3f, 3f, (i - 1.5f) * 0.25f, 2f, 0.8f);
        Synth.BandNoise(b, 0, 0.9f, 0.25f, 0.3f, 3f, 1500, 8000, 2f, 0);
        Synth.Reverb(b, 0.45f, 0.82f, 0.3f);
        Synth.Normalize(b, 0.8f);
        Synth.WriteWav(path, b);
        Console.WriteLine("Wrote " + Path.GetFullPath(path));
    }

    private static void Stats(string path)
    {
        byte[] d = File.ReadAllBytes(path);
        int ch = BitConverter.ToInt16(d, 22), bits = BitConverter.ToInt16(d, 34), rate = BitConverter.ToInt32(d, 24);
        if (bits != 16) throw new InvalidDataException(path + " is not 16-bit PCM");
        int pos = 12;
        while (pos < d.Length - 8 && System.Text.Encoding.ASCII.GetString(d, pos, 4) != "data") pos += 8 + BitConverter.ToInt32(d, pos + 4);
        int start = pos + 8, n = (d.Length - start) / 2 / ch;
        double sum = 0, peak = 0, low = 0, lowState = 0, k = 1 - Math.Exp(-2 * Math.PI * 100 / rate);
        for (int i = 0; i < n; i++)
        {
            double v = BitConverter.ToInt16(d, start + i * ch * 2) / 32768.0;
            sum += v * v;
            peak = Math.Max(peak, Math.Abs(v));
            lowState += k * (v - lowState);
            low += lowState * lowState;
        }
        Console.WriteLine(Path.GetFileName(path) + ": " + (n / (double)rate).ToString("0.00") + " s, RMS " + (10 * Math.Log10(sum / Math.Max(1, n) + 1e-12)).ToString("0.0") + " dB, peak " + peak.ToString("0.00") + ", below 100 Hz " + (100 * low / Math.Max(1e-12, sum)).ToString("0") + "%");
    }
}
