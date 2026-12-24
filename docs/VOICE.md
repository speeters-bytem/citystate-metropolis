# Voice: ask by speaking, and hear the answers

[Back to the README](../README.md)

In the guide window (G) you can hold a button or a key to ask, and have new answers read aloud. The speech is handled on your own PC: listening and reading aloud send nothing online. The sound is deleted as soon as it is understood. The text of your last question, and of the last answer that was read aloud, can stay in small files in the mod's folder until the next one. When you press Ask, the question goes to your AI assistant, just like a typed one. The mod never starts a program, so you start the helper `voice.ps1` yourself.

| What | English | Other languages |
|---|---|---|
| Understand what you say | Works with Windows itself. Whisper makes far fewer mistakes | Needs Whisper, a free extra: [below](#whisper) |
| Read answers aloud | Works with Windows itself | Needs a Windows voice for that language: [below](#the-voice-that-reads-the-answers) |

The texts of the window itself are in English.

## Start

1. In the game: Mods > Installed > Options for Claude Bridge. Under "Voice", turn on asking, reading aloud, or both.
2. In a terminal, in the folder of the scripts, and leave it open while you play:

   ```powershell
   powershell -ExecutionPolicy Bypass -File voice.ps1
   ```

   `Bypass` counts for this one start and changes nothing on your PC. When Windows still refuses, an administrator has blocked scripts: leave that as it is, and play without voice.
3. In the game, press G and open Ask Claude. Hold "Hold to talk", or V, wait for "Listening", and ask. Let go, check the text, and press Ask. Nothing is sent by itself.

The microphone is only on while you hold the button. Ctrl+C in the terminal stops the helper.

## The voice that reads the answers

Answers are read by a Windows voice for the language they are written in. The assistant answers in the language of your question and says which one that is.

**See which voices you have:**

```powershell
powershell -ExecutionPolicy Bypass -File voice.ps1 -List
```

**Add a voice for another language**, as [Microsoft describes](https://support.microsoft.com/topic/4c83a8d8-7486-42f7-8e46-2b0fdf753130):

1. In Windows, open the language settings and choose "Add a language".
2. Pick a language with the text-to-speech icon and press Next. Not every language has it.
3. Leave "Text-to-speech" ticked. Untick "Set as my Windows display language", or Windows itself changes language. Press Install.
4. Run `-List` again. When the new voice isn't there, restart the PC and look once more.

**Choose a voice.** Use a part of its name. This one is on a PC with Dutch (Belgium):

```powershell
powershell -ExecutionPolicy Bypass -File voice.ps1 -Voice Bart
```

That voice then reads all answers in its own language. An answer in another language gets a voice of that language, because a Dutch voice reading English can't be understood. To choose for good, start the helper with the same words each time, for example from a shortcut.

**Check it**, without the game. This reads one sentence aloud and names the voice:

```powershell
powershell -ExecutionPolicy Bypass -File voice.ps1 -Language nl -Say "Hallo, hoor je mij?"
```

Without a voice for the language it says "Windows has no Dutch voice". In the game the window says so too, and the answer is not read.

## Whisper

[Whisper](https://github.com/ggml-org/whisper.cpp) turns speech into text on your own PC and knows many languages with one and the same download. It is optional: without it, Windows listens in English.

| | |
|---|---|
| Program | whisper.cpp v1.9.2 for Windows, 8 MB, from its [GitHub releases](https://github.com/ggml-org/whisper.cpp/releases/tag/v1.9.2) |
| Language model | `ggml-small-q5_1.bin`, 190 MB, from the [model page of its author](https://huggingface.co/ggerganov/whisper.cpp) |
| License | MIT, both |
| Cost | Free, no account |
| Space | About 210 MB, in a folder `claude-bridge-whisper` next to the folder of the scripts |
| Rights | No administrator needed, and nothing is installed in Windows. It uses Microsoft's Visual C++ runtime, which most PCs with games have |

### Set it up

For an AI assistant: **ask the player first**. Say what it is, that it is 200 MB from GitHub and Hugging Face, and that voice also works in English without it. When a virus scanner objects, stop and tell the player; never turn one off.

Run this in PowerShell from inside the folder of the scripts. It takes fixed versions, and removes a file that is not exactly the one that was tested:

```powershell
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$to = Join-Path (Split-Path (Get-Location)) 'claude-bridge-whisper'
New-Item -ItemType Directory $to | Out-Null
$files = @(
  @('whisper.zip', 'https://github.com/ggml-org/whisper.cpp/releases/download/v1.9.2/whisper-bin-x64.zip', '49dcc16de826f20bd53d44f947a1ae49dfa81f86cad67a64d80820cb192d674a'),
  @('ggml-small-q5_1.bin', 'https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-small-q5_1.bin', 'ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb'))
foreach ($file in $files) {
  $path = Join-Path $to $file[0]
  Invoke-WebRequest $file[1] -OutFile $path -UseBasicParsing
  if ((Get-FileHash $path -Algorithm SHA256).Hash -ne $file[2]) { Remove-Item $path; throw "$($file[0]) is not the file it should be: removed" }
}
Expand-Archive "$to\whisper.zip" "$to\program"; Remove-Item "$to\whisper.zip"
```

The helper finds the folder by itself at its next start. In another place: `-Whisper "the folder"`.

### Check it

Without the microphone: let a Windows voice speak into a sound file, and let Whisper listen to that.

```powershell
powershell -ExecutionPolicy Bypass -File voice.ps1 -List
powershell -ExecutionPolicy Bypass -File voice.ps1 -Say "Where should I build the next school?" -SpeechTo "$env:TEMP\check.wav"
powershell -ExecutionPolicy Bypass -File voice.ps1 -Hear "$env:TEMP\check.wav"
Remove-Item "$env:TEMP\check.wav"
```

The first line must end with "Listening: Whisper with ggml-small-q5_1.bin". The third must print the sentence.

### Choose your language

Whisper finds out by itself which language you speak. It is more than twice as fast when you tell it, with the two-letter code of the language:

```powershell
powershell -ExecutionPolicy Bypass -File voice.ps1 -Language nl
```

### How good and how fast

Measured on 24 December 2026 with 24 short questions spoken by Windows voices, 16 English and 8 Dutch, on a laptop with a Core i9-11980HK while the game ran:

- 22 of the 24 had every word right, apart from capitals, punctuation and a split word. Two Dutch questions each had one word wrong. Windows itself had 10 of the 16 English ones right.
- About 2.5 seconds with `-Language`, about 6 without.

A real voice has worked in the game, but how many words it gets right was not measured. Neither were other languages and slower PCs. The [paper on Whisper](https://arxiv.org/abs/2212.04356) gives its small model 17% wrong words in Dutch, 16% in French and 8% in English, for recordings of read books. That is why the text always waits for you to check it.

Too slow? The base model is a third of the size and makes more mistakes: 28% in Dutch in the same test. Put `ggml-base-q5_1.bin` from the same page in the folder in place of the small one (SHA256 `422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898`). With more than one model in the folder, the largest is used.

### Remove it

Stop the helper and delete the folder `claude-bridge-whisper`. Nothing else was changed. The helper then uses Windows again.

## When it doesn't work

| What you see | What to do |
|---|---|
| There is no "Hold to talk" button | Both voice options are off. Turn them on under Mods > Installed > Options, and open the Ask Claude tab |
| "Voice is off" on the button | `voice.ps1` isn't running. Start it |
| "Windows has no ... voice" | [Add a voice](#the-voice-that-reads-the-answers) for that language |
| "Windows can't listen in ... by itself" | Set up [Whisper](#whisper), or leave out `-Language` and ask in English |
| "I didn't catch that" | Wait for "Listening" before you speak, and check in Windows which microphone is the default |
| "Whisper needs the Microsoft Visual C++ runtime" | Install the x64 version from [Microsoft](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist). It needs an administrator: ask the player first |
| "Whisper took longer than 40 seconds" | Use `-Language`, or the smaller model |
