using DndAi.Core.Speech;

namespace DndAi.Core.Audio;

/// <summary>The app's short sounds.</summary>
public enum SoundEffect
{
    DiceRoll,
    Critical,
    Fumble,
    Page,
    CombatStart,
    LevelUp,
    Letter,
    Attention,
    Heartbeat,
    Hit,
    Heal,
}

/// <summary>Plays the app's short sounds. The app sets one up at start; tests and screens without sound have none.</summary>
public interface ISoundEffectsPlayer
{
    void Play(SoundEffect effect);
}

/// <summary>Where every screen asks for a sound: the app's player when there is one, silence otherwise.</summary>
public static class Sfx
{
    public static ISoundEffectsPlayer? Player { get; set; }

    public static void Play(SoundEffect effect) => Player?.Play(effect);
}

/// <summary>
/// Makes the app's sounds from math (no recordings), so nothing has to be downloaded, bundled or credited. Each one is the
/// same every time, except the dice, which come in a few throws.
/// </summary>
public static class SoundSynth
{
    public const int SampleRate = 44100;

    /// <summary>How many different dice throws there are.</summary>
    public const int DiceVariants = 3;

    /// <summary>Bump when a sound changes, so the files made by an older version are made again.</summary>
    public const int Version = 1;

    public static SpeechAudio Make(SoundEffect effect, int variant = 0) => new(Normalize(effect switch
    {
        SoundEffect.DiceRoll => Dice(variant),
        SoundEffect.Critical => Critical(),
        SoundEffect.Fumble => Fumble(),
        SoundEffect.Page => Page(),
        SoundEffect.CombatStart => Drums(),
        SoundEffect.LevelUp => LevelUp(),
        SoundEffect.Letter => Letter(),
        SoundEffect.Attention => Chime(),
        SoundEffect.Heartbeat => Heartbeat(),
        SoundEffect.Hit => Hit(),
        SoundEffect.Heal => Heal(),
        _ => new float[SampleRate / 10],
    }), SampleRate);

    private static float[] Buffer(double seconds) => new float[(int)(seconds * SampleRate)];

    private static int At(double seconds) => (int)(seconds * SampleRate);

    /// <summary>Dice tumbling on a wooden table: knocks that come closer and softer until they settle.</summary>
    private static float[] Dice(int variant)
    {
        var random = new Random(1234 + variant * 97);
        var buffer = Buffer(1.1);
        var time = 0.0;
        var amplitude = 1.0;
        for (var hit = 0; hit < 9 && time < 0.95; hit++)
        {
            Knock(buffer, time, amplitude, random);
            // Now and then a die rattles against another right after the knock.
            if (random.NextDouble() < 0.5)
                Knock(buffer, time + 0.012 + random.NextDouble() * 0.02, amplitude * 0.45, random);
            time += 0.05 + random.NextDouble() * 0.11 * (1 - hit / 12.0);
            amplitude *= 0.72 + random.NextDouble() * 0.12;
        }
        return buffer;
    }

    private static void Knock(float[] buffer, double at, double amplitude, Random random)
    {
        var start = At(at);
        var click = new Biquad(2400 + random.NextDouble() * 2200, 6);
        var body = 170 + random.NextDouble() * 90;
        var ring = 1500 + random.NextDouble() * 1300;
        for (var i = 0; i < At(0.07) && start + i < buffer.Length; i++)
        {
            var t = (double)i / SampleRate;
            var noise = random.NextDouble() * 2 - 1;
            var sample = click.Next(noise) * Math.Exp(-t / 0.006) * 0.9
                + Math.Sin(2 * Math.PI * ring * t) * Math.Exp(-t / 0.012) * 0.35
                + Math.Sin(2 * Math.PI * body * t) * Math.Exp(-t / 0.02) * 0.5;
            buffer[start + i] += (float)(sample * amplitude);
        }
    }

    /// <summary>A bell-like tone: a few inharmonic partials that ring out.</summary>
    private static void Bell(float[] buffer, double at, double frequency, double amplitude, double decay)
    {
        double[] ratios = [1, 2.0, 2.76, 4.07, 5.4];
        double[] gains = [1, 0.45, 0.35, 0.18, 0.1];
        var start = At(at);
        for (var i = 0; start + i < buffer.Length; i++)
        {
            var t = (double)i / SampleRate;
            var sample = 0.0;
            for (var p = 0; p < ratios.Length; p++)
                sample += gains[p] * Math.Sin(2 * Math.PI * frequency * ratios[p] * t) * Math.Exp(-t / (decay / (1 + p * 0.6)));
            buffer[start + i] += (float)(sample * amplitude * Math.Min(1, t / 0.003));
        }
    }

    /// <summary>A natural 20: a bright rising chime with a shimmer.</summary>
    private static float[] Critical()
    {
        var buffer = Buffer(1.8);
        double[] notes = [1046.5, 1318.5, 1568.0, 2093.0];
        for (var n = 0; n < notes.Length; n++)
            Bell(buffer, n * 0.07, notes[n], 0.6, 0.9);
        var random = new Random(20);
        for (var k = 0; k < 14; k++)
            Bell(buffer, 0.15 + random.NextDouble() * 0.9, 3000 + random.NextDouble() * 3000, 0.08, 0.12);
        return buffer;
    }

    /// <summary>A natural 1: a dull knock and a low tone that sinks.</summary>
    private static float[] Fumble()
    {
        var buffer = Buffer(1.1);
        var phase = 0.0;
        for (var i = 0; i < buffer.Length; i++)
        {
            var t = (double)i / SampleRate;
            var frequency = 196 - 98 * Math.Min(1, t / 0.7);
            phase += 2 * Math.PI * frequency / SampleRate;
            var tone = (Math.Sin(phase) + 0.3 * Math.Sin(3 * phase)) * Math.Exp(-t / 0.35) * Math.Min(1, t / 0.01);
            buffer[i] = (float)(tone * 0.7);
        }
        Knock(buffer, 0, 0.8, new Random(1));
        return buffer;
    }

    /// <summary>A page turning: a swoosh of paper that rises in pitch, and a soft flap at the end.</summary>
    private static float[] Page()
    {
        var buffer = Buffer(0.55);
        var random = new Random(7);
        var filter = new Biquad(1500, 1.2);
        for (var i = 0; i < buffer.Length; i++)
        {
            var t = (double)i / SampleRate;
            if (i % 64 == 0)
                filter = filter.Retuned(1500 + 2800 * Math.Min(1, t / 0.35), 1.2);
            var envelope = Math.Min(1, t / 0.06) * Math.Exp(-Math.Max(0, t - 0.08) / 0.12);
            buffer[i] = (float)(filter.Next(random.NextDouble() * 2 - 1) * envelope * 0.8);
        }
        var flap = new Biquad(900, 2);
        for (var i = 0; i < At(0.05); i++)
        {
            var t = (double)i / SampleRate;
            buffer[At(0.38) + i] += (float)(flap.Next(random.NextDouble() * 2 - 1) * Math.Exp(-t / 0.012) * 0.5);
        }
        return buffer;
    }

    private static void Drum(float[] buffer, double at, double amplitude, Random random)
    {
        var start = At(at);
        var phase = 0.0;
        var noise = new Biquad(300, 0.8);
        for (var i = 0; i < At(0.7) && start + i < buffer.Length; i++)
        {
            var t = (double)i / SampleRate;
            var frequency = 60 + 55 * Math.Exp(-t / 0.05);
            phase += 2 * Math.PI * frequency / SampleRate;
            var sample = Math.Sin(phase) * Math.Exp(-t / 0.22) + noise.Next(random.NextDouble() * 2 - 1) * Math.Exp(-t / 0.03) * 0.6;
            buffer[start + i] += (float)(sample * amplitude * Math.Min(1, t / 0.002));
        }
    }

    /// <summary>A fight begins: war drums.</summary>
    private static float[] Drums()
    {
        var buffer = Buffer(1.5);
        var random = new Random(3);
        Drum(buffer, 0, 1, random);
        Drum(buffer, 0.32, 0.8, random);
        Drum(buffer, 0.64, 1, random);
        return buffer;
    }

    /// <summary>A level up: a rising arpeggio that ends in a chord.</summary>
    private static float[] LevelUp()
    {
        var buffer = Buffer(2.2);
        double[] notes = [523.3, 659.3, 784.0, 1046.5];
        for (var n = 0; n < notes.Length; n++)
            Bell(buffer, n * 0.12, notes[n], 0.5, 0.6);
        foreach (var note in notes)
            Bell(buffer, 0.55, note, 0.35, 1.3);
        return buffer;
    }

    /// <summary>A letter: paper unfolding and a soft two-note chime.</summary>
    private static float[] Letter()
    {
        var buffer = Buffer(1.2);
        var page = Page();
        for (var i = 0; i < page.Length; i++)
            buffer[i] += page[i] * 0.7f;
        Bell(buffer, 0.3, 1318.5, 0.3, 0.6);
        Bell(buffer, 0.45, 1760, 0.3, 0.7);
        return buffer;
    }

    /// <summary>Something needs the player: a gentle two-note chime.</summary>
    private static float[] Chime()
    {
        var buffer = Buffer(0.9);
        Bell(buffer, 0, 880, 0.5, 0.5);
        Bell(buffer, 0.14, 1318.5, 0.5, 0.6);
        return buffer;
    }

    /// <summary>A heartbeat, for a character at 0 hit points: lub-dub.</summary>
    private static float[] Heartbeat()
    {
        var buffer = Buffer(1.0);
        Thump(buffer, 0, 1);
        Thump(buffer, 0.26, 0.7);
        return buffer;
    }

    private static void Thump(float[] buffer, double at, double amplitude)
    {
        var start = At(at);
        var phase = 0.0;
        for (var i = 0; i < At(0.25) && start + i < buffer.Length; i++)
        {
            var t = (double)i / SampleRate;
            phase += 2 * Math.PI * (48 + 20 * Math.Exp(-t / 0.03)) / SampleRate;
            buffer[start + i] += (float)(Math.Sin(phase) * Math.Exp(-t / 0.07) * Math.Min(1, t / 0.005) * amplitude);
        }
    }

    /// <summary>A blow lands on a token: a dull thud under a short crack, and a faint ring of metal.</summary>
    private static float[] Hit()
    {
        var buffer = Buffer(0.45);
        var random = new Random(11);
        var crack = new Biquad(1900, 1.4);
        var phase = 0.0;
        for (var i = 0; i < buffer.Length; i++)
        {
            var t = (double)i / SampleRate;
            phase += 2 * Math.PI * (85 + 70 * Math.Exp(-t / 0.025)) / SampleRate;
            var thud = Math.Sin(phase) * Math.Exp(-t / 0.09) * Math.Min(1, t / 0.002);
            var noise = crack.Next(random.NextDouble() * 2 - 1) * Math.Exp(-t / 0.016);
            var ring = Math.Sin(2 * Math.PI * 640 * t) * Math.Exp(-t / 0.07) * 0.12 + Math.Sin(2 * Math.PI * 1365 * t) * Math.Exp(-t / 0.045) * 0.07;
            buffer[i] = (float)(thud * 0.9 + noise * 0.8 + ring);
        }
        return buffer;
    }

    /// <summary>Hit points come back: a soft shimmer that rises.</summary>
    private static float[] Heal()
    {
        var buffer = Buffer(1.2);
        Bell(buffer, 0, 784.0, 0.32, 0.45);
        Bell(buffer, 0.09, 1046.5, 0.32, 0.55);
        Bell(buffer, 0.18, 1568.0, 0.28, 0.7);
        return buffer;
    }

    /// <summary>Peaks at 0.85, with a short fade at both ends so nothing clicks.</summary>
    private static float[] Normalize(float[] samples)
    {
        var peak = samples.Length == 0 ? 0 : samples.Max(s => Math.Abs(s));
        var gain = peak > 0 ? 0.85f / peak : 0;
        var fade = Math.Min(At(0.004), samples.Length / 2);
        for (var i = 0; i < samples.Length; i++)
        {
            var edge = Math.Min(1f, Math.Min(i, samples.Length - 1 - i) / (float)Math.Max(1, fade));
            samples[i] *= gain * edge;
        }
        return samples;
    }

    /// <summary>A band-pass filter (RBJ's cookbook), enough to color noise into a knock or a swoosh.</summary>
    private sealed class Biquad
    {
        private readonly double _b0, _b2, _a1, _a2;
        private double _x1, _x2, _y1, _y2;

        public Biquad(double frequency, double q)
        {
            var w = 2 * Math.PI * frequency / SampleRate;
            var alpha = Math.Sin(w) / (2 * q);
            var a0 = 1 + alpha;
            _b0 = alpha / a0;
            _b2 = -alpha / a0;
            _a1 = -2 * Math.Cos(w) / a0;
            _a2 = (1 - alpha) / a0;
        }

        /// <summary>The same filter at another pitch, keeping its state so a sweep does not click.</summary>
        public Biquad Retuned(double frequency, double q) => new(frequency, q) { _x1 = _x1, _x2 = _x2, _y1 = _y1, _y2 = _y2 };

        public double Next(double x)
        {
            var y = _b0 * x + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1;
            _x1 = x;
            _y2 = _y1;
            _y1 = y;
            return y;
        }
    }
}

/// <summary>Writes each sound to a WAV file once (<c>%AppData%\DndAi\sonidos</c>), for a player that plays files.</summary>
public sealed class SoundEffectsLibrary
{
    private readonly object _gate = new();

    public SoundEffectsLibrary(string folder) => Folder = folder;

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "sonidos");

    public string Folder { get; }

    /// <summary>The file of a sound, made the first time it is asked for. The dice pick one of their throws.</summary>
    public string PathOf(SoundEffect effect, int variant = 0)
    {
        variant = effect == SoundEffect.DiceRoll ? Math.Abs(variant) % SoundSynth.DiceVariants : 0;
        var name = $"{effect.ToString().ToLowerInvariant()}{(effect == SoundEffect.DiceRoll ? "-" + variant : "")}-v{SoundSynth.Version}.wav";
        var path = Path.Combine(Folder, name);
        // The app makes them all in the background at start while a screen may already ask for one.
        lock (_gate)
        {
            if (File.Exists(path))
                return path;
            Directory.CreateDirectory(Folder);
            var partial = path + ".part";
            WaveFile.Write(partial, SoundSynth.Make(effect, variant));
            File.Move(partial, path, overwrite: true);
            return path;
        }
    }

    /// <summary>Makes every sound's file now, so the first roll does not wait for its sound to be made.</summary>
    public void MakeAll()
    {
        foreach (var effect in Enum.GetValues<SoundEffect>())
        {
            var variants = effect == SoundEffect.DiceRoll ? SoundSynth.DiceVariants : 1;
            for (var variant = 0; variant < variants; variant++)
                PathOf(effect, variant);
        }
    }
}
