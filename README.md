# procedural-game-audio

Sound effects, ambience loops and music for games, generated entirely from code.

No samples, no sound packs, no licenses to track. One small C# file synthesizes every
sound from oscillators, filtered noise, FM bells, plucked strings and a reverb, and writes
ready-to-use 44.1 kHz stereo WAV files.

I built this for my own Unity RPG, *Aethermoor*, because as a student I could not afford
sound libraries and did not want to ship assets with unclear licenses. It produces all 74
starter sounds in about 7 seconds, and the same input always gives the same file, so the
sounds can be rebuilt any time instead of stored.

## What you get

| Kind | Count | Examples |
|---|---|---|
| Sound effects | 64 | UI clicks and panels, coins, pickups, equip, crafting, anvil, quest accept and complete, level up, sword swings and hits, crits, misses, 15 spell types, gathering (chop, mine, pick), footsteps, jump, land, splash |
| Ambience loops (30 s, seamless) | 5 | `forest_birds`, `snow_wind`, `night_drone`, `summer_cicadas`, `deep_cave` |
| Music loops (seamless) | 5 | `menu_dorian`, `meadow_lydian`, `frost_minor`, `shadow_minor`, `sunrise_major` |

Run `procaudio list` for every name.

## Quick start

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download) or newer (Windows, macOS or Linux).

```sh
git clone https://github.com/hostunknown/procedural-game-audio.git
cd procedural-game-audio
dotnet run -c Release -- render out
```

The files land in `out/sfx`, `out/ambience` and `out/music`. Drop them into Unity, Godot,
Unreal or any engine that reads WAV.

### Commands

```sh
dotnet run -c Release -- list                          # every sound it can make
dotnet run -c Release -- render out                    # render everything into ./out
dotnet run -c Release -- render out --only coins,hit_1 # render only some sounds
dotnet run -c Release -- stats out/music/*.wav         # length, loudness (RMS), peak, low end
dotnet run -c Release -- example                       # render the custom sound shown below
```

Or build once and use the executable:

```sh
dotnet build -c Release -o bin
./bin/procaudio render out
```

## Make your own sounds

Everything is in [`src/Synth.cs`](src/Synth.cs). A sound is a stereo buffer you add layers to:

```csharp
Synth.Seed("custom_powerup");                       // same seed = same sound every time
var b = new Synth.Buf(1.6f);                        // 1.6 seconds of silence

float[] notes = { 0, 4, 7, 12 };                     // a rising major arpeggio
for (int i = 0; i < notes.Length; i++)
    Synth.Bell(b, i * 0.07f, 1.2f, Synth.Note(notes[i] + 3), 0.3f, 3f, (i - 1.5f) * 0.25f, 2f, 0.8f);

Synth.BandNoise(b, 0, 0.9f, 0.25f, 0.3f, 3f, 1500, 8000, 2f, 0); // a sweeping shimmer
Synth.Reverb(b, 0.45f, 0.82f, 0.3f);
Synth.Normalize(b, 0.8f);
Synth.WriteWav("custom_powerup.wav", b);
```

### Building blocks

| Function | What it makes |
|---|---|
| `Tone(b, start, dur, f0, f1, amp, attack, decay, wave, pan, vibrato)` | sine / triangle / saw / square tone with a pitch glide (`wave` 0 to 3) |
| `Noise(b, start, dur, amp, attack, decay, low, high, pan, sweepTo)` | filtered noise for hits, whooshes, fire, wind |
| `BandNoise(b, start, dur, amp, attack, decay, f0, f1, q, pan)` | resonant noise with a moving centre: swings, magic, breath |
| `Bell(b, start, dur, f, amp, decay, pan, ratio, index)` | FM bell: coins, metal, ice, chimes |
| `Pluck(b, start, f, amp, dur, bright, pan)` | Karplus-Strong plucked string: harp, arpeggios |
| `Pad(...)`, `Flute(...)` | detuned soft pads and a breathy flute for music |
| `Reverb(b, wet, room, damp)` | Freeverb-style room (8 combs and 4 all-pass filters per channel) |
| `Ambience(seconds, windAmp, windCut, extra)` | gusting wind bed + your own layers, made seamless |
| `Song` + `RenderSong(song)` | chord pads, bass, arpeggios, bells and a generated flute melody in any key and mode, as a seamless loop |
| `Note(semitones)` | frequency of a note, counted in semitones from A4 (440 Hz) |

Add a new effect to the list in `Sfx()` and it shows up in `list` and `render` automatically.

## How it works

- Every voice is plain math on float arrays: no audio libraries, no dependencies.
- Envelopes are an attack ramp and an exponential decay, so sounds stay short and punchy.
- Loops are made seamless by rendering a few seconds past the end and folding that tail back onto the start.
- Random choices use a seeded generator (FNV-1a hash of the sound name), so renders are reproducible on every machine.

## Use in your project

The code is MIT licensed, and so are the sounds you generate with it: use them in free or
commercial games, edit them, or ship the generator inside your tools. A credit is nice but
not required.

## About

Made by a game design student while building *Aethermoor*, with help from AI coding
assistants (Claude) for parts of the DSP code and the documentation. Issues and pull
requests are welcome, especially new presets, better instruments, or exporters for other
formats.
