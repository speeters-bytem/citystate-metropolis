# Voice for the guide window: speech to text and text to speech on this PC. Nothing goes online, and neither sound nor text is kept.
# The player starts this in a terminal of their own and stops it with Ctrl+C or by closing that window; the mod never starts a program:
#
#   powershell -ExecutionPolicy Bypass -File voice.ps1        (Bypass counts for this one start, not for the PC)
#
# -Language nl    the language that is spoken, as a two-letter code. Without it Whisper finds out itself, which takes longer, and Windows listens in English
# -Voice Bart     the voice that reads answers in its language aloud, by (part of) its name
# -Whisper DIR    the folder with Whisper, when it isn't claude-bridge-whisper next to the folder of this file. Without Whisper, Windows' own speech recognizer listens
# To look and check, without the game or the microphone; each of these stops by itself:
# -List           which voices there are, and what listens
# -Say TEXT       reads the text aloud once. With -SpeechTo FILE it goes into a sound file instead
# -Hear FILE      what is said in a sound file (.wav)
#
# Three files in the bridge folder, each with one writer:
#   voice.json         the mod     {"listen": an id while the player holds the button or key, else null, "say": {"id", "text", "language"} to read aloud, or null to stop reading}
#                                  Written again every half second while the button is held: when that stops, the microphone closes by itself
#   voice-heard.json   this        {"id": of the press, "state": starting, listening, working, done or error, "text", "language", "error"}
#   voice-ready.json   this        {"ears", "voice", "reading", "note": what is missing to read aloud, "deaf": what is missing to listen}, every 2 seconds and at every change, so that the mod can see that this runs
#
# -Folder takes another bridge folder. For tests: -Wav FILE is the sound in place of the microphone.
param([string]$Language = 'auto', [string]$Voice = '', [string]$Whisper = '', [switch]$List, [string]$Say = '', [string]$Hear = '', [string]$SpeechTo = '', [string]$Wav = '',
    [string]$Folder = "$env:USERPROFILE\AppData\LocalLow\Andy Sztark\Citystate Metropolis\ModSettings\353d434897df4684885a63703aeeaa2e\bridge")
$ErrorActionPreference = 'Stop'
$KeyLost = 2        # Seconds without a new voice.json: the game is gone
$Longest = 30       # Seconds the microphone may be open for one question
$Patience = 40      # Seconds Whisper may take
$Silent = 400       # The loudest sample of a recording without speech, of 32767: Whisper makes up words for silence
$utf8 = New-Object System.Text.UTF8Encoding $false
$orders = Join-Path $Folder 'voice.json'
$Language = ($Language.ToLower() -split '[-_]')[0]
$only = $List -or $Say -or $Hear

function Put([string]$name, $data) {
    $path = Join-Path $Folder $name
    for ($i = 0; $i -lt 10; $i++) {
        try { [IO.File]::WriteAllText("$path.tmp", ($data | ConvertTo-Json -Compress), $utf8); Move-Item "$path.tmp" $path -Force; return }
        catch { Start-Sleep -Milliseconds 30 }    # Being read at this very moment
    }
}
# What was said goes to the game only, not to this window
function Tell([string]$id, [string]$state, [string]$text = '', [string]$why = '') {
    if ($only) { if ($why) { throw $why }; if ($state -eq 'done') { $script:result = $text }; return }
    Put 'voice-heard.json' @{ id = $id; state = $state; text = ($text -replace '\s+', ' ').Trim(); language = $heardIn; error = $why }
    Write-Host ("{0:HH:mm:ss}  {1} {2}" -f (Get-Date), $state, $why)
}
function Beat {
    if (!$only) { Put 'voice-ready.json' @{ ears = [bool]($ears -or $cli); voice = [bool]$voices; reading = [bool]$until; note = $note; deaf = $deaf } }
    $script:beat = (Get-Date).AddSeconds(2)
}
function Named([string]$code) { try { ([Globalization.CultureInfo]::GetCultureInfo($code).EnglishName -replace ' \(.*', '') } catch { $code } }

# --- Reading aloud, with the voices of Windows

$voices = @(); $mouth = $null; $player = $null; $until = $null; $note = ''; $heardIn = ''
try {
    Add-Type -AssemblyName System.Runtime.WindowsRuntime
    $null = [Windows.Media.SpeechSynthesis.SpeechSynthesizer, Windows.Media.SpeechSynthesis, ContentType = WindowsRuntime]
    $mouth = New-Object Windows.Media.SpeechSynthesis.SpeechSynthesizer
    $voices = @([Windows.Media.SpeechSynthesis.SpeechSynthesizer]::AllVoices)
    $asTask = [WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
    $asTask = $asTask.MakeGenericMethod([Windows.Media.SpeechSynthesis.SpeechSynthesisStream])
} catch { $voices = @(); Write-Host "No voice to read aloud: $($_.Exception.Message)" }
$chosen = $null
if ($Voice) {
    $chosen = $voices | Where-Object { $_.DisplayName -like "*$Voice*" } | Select-Object -First 1
    if (!$chosen) { Write-Host "Windows has no voice called $Voice. There are: $(($voices | ForEach-Object { "$($_.DisplayName) ($($_.Language))" }) -join ', ')"; exit 1 }
}

# The chosen voice for its own language; else one for that language; never one of another language, which can't be understood
function VoiceFor([string]$code) {
    $two = ($code.ToLower() -split '[-_]')[0]
    $fit = @($voices | Where-Object { ($_.Language -split '-')[0] -eq $two })
    if ($chosen -and $fit.DisplayName -contains $chosen.DisplayName) { return $chosen }
    @(@($fit | Where-Object { $_.Language -eq $code -and $code -like '*-*' }) + @($fit | Where-Object { $_.DisplayName -like '*Zira*' }) + $fit)[0]
}

function Hush { if ($script:until) { if ($player) { $player.Stop() }; $script:until = $null; Beat } }

function Read-Aloud([string]$text, [string]$code) {
    # The language that the AI gave with its answer, else the player's own, else that of the chosen voice
    if (!$code) { $code = if ($Language -ne 'auto') { $Language } elseif ($heardIn) { $heardIn } elseif ($chosen) { $chosen.Language } else { 'en' } }
    $with = VoiceFor $code
    $script:note = if ($with) { '' } else { "Windows has no $(Named $code) voice. See docs/VOICE.md to add one" }
    if (!$with) { Write-Host $note; Beat; return }
    $mouth.Voice = $with
    $stream = $asTask.Invoke($null, @($mouth.SynthesizeTextToStreamAsync($text))).Result
    $sound = New-Object IO.MemoryStream
    [IO.WindowsRuntimeStreamExtensions]::AsStreamForRead($stream).CopyTo($sound)
    $stream.Dispose()
    $sound.Position = 0
    if ($SpeechTo) { [IO.File]::WriteAllBytes($SpeechTo, $sound.ToArray()) }
    else { $script:player = New-Object Media.SoundPlayer $sound; $player.Play() }
    # Bytes a second are at byte 28 of a .wav file
    $script:until = (Get-Date).AddSeconds($sound.Length / [BitConverter]::ToInt32($sound.ToArray(), 28))
    Beat
}

# --- Listening: with Whisper when it is there, else with what Windows has

$ears = $null; $cli = $null; $model = $null; $job = $null; $jobAt = $null; $recording = $false; $deaf = ''
$temp = Join-Path ([IO.Path]::GetTempPath()) "claude-bridge-voice-$PID"    # One question at a time, removed as soon as it is understood
if (!$Whisper) { $Whisper = Join-Path (Split-Path $PSScriptRoot) 'claude-bridge-whisper' }
elseif (!(Test-Path $Whisper)) { Write-Host "No folder $Whisper"; exit 1 }
if (Test-Path $Whisper) {
    $cli = Get-ChildItem $Whisper -Recurse -Filter 'whisper-cli.exe' | Select-Object -First 1 -ExpandProperty FullName
    $model = Get-ChildItem $Whisper -Recurse -Filter 'ggml-*.bin' | Sort-Object Length -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (!$cli -or !$model) { Write-Host "Whisper is not complete in $Whisper, so Windows listens. See docs/VOICE.md"; $cli = $null }
}
if ($cli) {
    Add-Type -Namespace ClaudeBridge -Name Sound -MemberDefinition @'
[DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int mciSendString(string command, System.Text.StringBuilder answer, int size, IntPtr window);
[DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern bool mciGetErrorString(int error, System.Text.StringBuilder text, int size);
public static void Do(string command) {
    int error = mciSendString(command, null, 0, IntPtr.Zero);
    if (error == 0) return;
    var text = new System.Text.StringBuilder(256);
    mciGetErrorString(error, text, 256);
    throw new Exception(text.ToString());
}
// The seconds and the loudest sample of a 16 bit .wav file
public static double[] Look(byte[] file) {
    int at = 12;
    while (at + 8 < file.Length && System.Text.Encoding.ASCII.GetString(file, at, 4) != "data") at += 8 + BitConverter.ToInt32(file, at + 4);
    int peak = 0;
    for (int i = at + 8; i + 1 < file.Length; i += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(file, i)));
    return new double[] { Math.Max(0, file.Length - at - 8) / (double)BitConverter.ToInt32(file, 28), peak };
}
'@
} else {
    try {
        Add-Type -AssemblyName System.Speech
        $code = if ($Language -eq 'auto') { 'en' } else { $Language }
        $found = [System.Speech.Recognition.SpeechRecognitionEngine]::InstalledRecognizers() | Where-Object { $_.Culture.TwoLetterISOLanguageName -eq $code } | Select-Object -First 1
        if (!$found) { throw "Windows can't listen in $(Named $code) by itself. Whisper can: see docs/VOICE.md" }
        $ears = New-Object System.Speech.Recognition.SpeechRecognitionEngine $found
        $ears.LoadGrammar((New-Object System.Speech.Recognition.DictationGrammar))
        # The player decides when it ends, by letting go of the key: a pause to think doesn't
        $ears.InitialSilenceTimeout = $ears.BabbleTimeout = [TimeSpan]::Zero
        Register-ObjectEvent $ears SpeechRecognized -SourceIdentifier part | Out-Null
        Register-ObjectEvent $ears RecognizeCompleted -SourceIdentifier done | Out-Null
    } catch { $ears = $null; $deaf = $_.Exception.Message; Write-Host "No speech to text: $deaf" }
}

$listening = $false; $question = ''; $opened = $null; $beat = [DateTime]::MinValue; $result = $null
$parts = New-Object System.Collections.Generic.List[string]

function Forget {
    if ($job -and !$job.HasExited) { $job.Kill(); $job.WaitForExit(2000) | Out-Null }
    $script:job = $null
    Remove-Item "$temp.wav", "$temp.json" -ErrorAction SilentlyContinue
}

# Hands the recording to Whisper, which works on it while this goes on
function Understand([string]$file) {
    $seconds, $peak = [ClaudeBridge.Sound]::Look([IO.File]::ReadAllBytes($file))
    if ($seconds -lt 0.3 -or $peak -lt $Silent) { Forget; Tell $question 'done'; return }
    # Whisper looks at 30 seconds, also for a short question: half of that takes half the time. 50 steps are a second
    $window = [Math]::Min(1500, [Math]::Max(768, [int]($seconds * 50) + 128))
    $threads = [Math]::Min(8, [Math]::Max(2, [int]([Environment]::ProcessorCount / 2)))
    $start = New-Object Diagnostics.ProcessStartInfo $cli
    $start.Arguments = "-m `"$model`" -f `"$file`" -l $Language -t $threads -ac $window -nt -np -sns -oj -of `"$temp`""
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $script:job = [Diagnostics.Process]::Start($start)
    $script:jobAt = Get-Date
    try { $job.PriorityClass = 'BelowNormal' } catch { }    # The game goes first
    Tell $question 'working'
}

function Understood {
    try {
        if (!$job.HasExited) { throw "Whisper took longer than $Patience seconds. A smaller model is faster" }
        if ($job.ExitCode -eq -1073741515) { throw 'Whisper needs the Microsoft Visual C++ runtime. See docs/VOICE.md' }
        if ($job.ExitCode -or !(Test-Path "$temp.json")) { throw "Whisper stopped with code $($job.ExitCode)" }
        $said = [IO.File]::ReadAllText("$temp.json", $utf8) | ConvertFrom-Json
        $text = (($said.transcription | ForEach-Object { $_.text }) -join '').Trim()
        if ($text -match '^[\[(*].*[\])*]$') { $text = '' }    # [music] and the like
        if ($text) { $script:heardIn = [string]$said.result.language }
    } finally { Forget }
    Tell $question 'done' $text
}

# Closes the microphone, whatever happens, and tells what was heard
function Finish {
    $script:listening = $false
    if ($cli) {
        $file = $Wav
        if ($recording) {
            $script:recording = $false
            $file = "$temp.wav"
            try { [ClaudeBridge.Sound]::Do('stop cbvoice'); [ClaudeBridge.Sound]::Do("save cbvoice `"$file`"") } finally { [ClaudeBridge.Sound]::Do('close cbvoice') }
        }
        Understand $file
        return
    }
    try {
        $ears.RecognizeAsyncStop()
        [void](Wait-Event -SourceIdentifier done -Timeout 5)
    } finally {
        $ears.SetInputToNull()
        Get-Event -SourceIdentifier done -ErrorAction SilentlyContinue | Remove-Event
    }
    Get-Event -SourceIdentifier part -ErrorAction SilentlyContinue | Sort-Object EventIdentifier | ForEach-Object { $parts.Add($_.SourceEventArgs.Result.Text); Remove-Event -EventIdentifier $_.EventIdentifier }
    $text = $parts -join ' '
    $parts.Clear()
    if ($text) { $script:heardIn = $ears.RecognizerInfo.Culture.TwoLetterISOLanguageName }
    Tell $question 'done' $text
}

function Listen([string]$id) {
    if (!$ears -and !$cli) { throw $deaf }
    Hush            # Or it hears itself
    Forget
    $parts.Clear()
    Get-Event -ErrorAction SilentlyContinue | Remove-Event
    $script:question = $id
    Tell $id 'starting'
    if ($cli) {
        if (!$Wav) {
            [ClaudeBridge.Sound]::Do('open new type waveaudio alias cbvoice')
            try {
                [ClaudeBridge.Sound]::Do('set cbvoice format tag pcm bitspersample 16 channels 1 samplespersec 16000 bytespersec 32000 alignment 2')
                [ClaudeBridge.Sound]::Do('record cbvoice')
            } catch { [ClaudeBridge.Sound]::Do('close cbvoice'); throw }
            $script:recording = $true
        }
        $script:listening = $true
        $script:opened = Get-Date
    } else {
        try {
            if ($Wav) { $ears.SetInputToWaveFile($Wav) } else { $ears.SetInputToDefaultAudioDevice() }
            $script:listening = $true
            $script:opened = Get-Date
            $ears.RecognizeAsync([System.Speech.Recognition.RecognizeMode]::Multiple)
        } catch { $script:listening = $false; $ears.SetInputToNull(); throw }
    }
    Tell $id 'listening'
}

$listens = if ($cli) { "Whisper with $(Split-Path $model -Leaf), $(if ($Language -eq 'auto') { 'any language' } else { Named $Language })" } elseif ($ears) { "Windows, $($ears.RecognizerInfo.Culture.EnglishName)" } else { "nothing. $deaf" }
if ($only) {
    try {
        if ($List) { $voices | ForEach-Object { '{0,-6} {1}' -f $_.Language, $_.DisplayName }; "Listening: $listens" }
        if ($Say) {
            Read-Aloud $Say ''
            if (!$until) { exit 1 }
            "Read by $($mouth.Voice.DisplayName) ($($mouth.Voice.Language))"
            if (!$SpeechTo) { while ((Get-Date) -lt $until) { Start-Sleep -Milliseconds 100 } }
        }
        if ($Hear) {
            $Wav = (Resolve-Path $Hear).Path
            $from = Get-Date
            if ($cli) { Understand $Wav; if ($job) { [void]$job.WaitForExit($Patience * 1000); Understood } }
            elseif ($ears) { Listen 'check'; [void](Wait-Event -SourceIdentifier done -Timeout $Patience); Get-Event -SourceIdentifier done | Remove-Event; $ears.SetInputToNull(); $result = (Get-Event -SourceIdentifier part -ErrorAction SilentlyContinue | ForEach-Object { $_.SourceEventArgs.Result.Text }) -join ' ' }
            else { throw $deaf }
            "Heard in {0:0.0} s{1}: {2}" -f ((Get-Date) - $from).TotalSeconds, $(if ($heardIn) { " ($(Named $heardIn))" }), $result
        }
        exit 0
    } catch { Write-Host $_.Exception.Message; exit 1 } finally { Forget }
}

if (!(Test-Path $Folder)) { Write-Host "No folder $Folder. Start the game with the mod on, and load a city, first."; exit 1 }
# What was asked before this started is over
$last = [DateTime]::MinValue; $said = ''; $held = Get-Date
if (Test-Path $orders) { $last = [IO.File]::GetLastWriteTimeUtc($orders); try { $said = [string]([IO.File]::ReadAllText($orders, $utf8) | ConvertFrom-Json).say.id } catch { } }
Write-Host "Voice is ready. Listening: $listens. The microphone is only open while you hold the button or key in the game. Ctrl+C stops this."
try {
    while ($true) {
        $id = $question
        $order = $null
        try {
            if ($until -and (Get-Date) -gt $until) { $until = $null; Beat }
            if ((Get-Date) -gt $beat) { Beat }
            if ($job -and ($job.HasExited -or ((Get-Date) - $jobAt).TotalSeconds -gt $Patience)) { Understood }
            if ($listening -and (((Get-Date) - $held).TotalSeconds -gt $KeyLost -or ((Get-Date) - $opened).TotalSeconds -gt $Longest)) { Finish }
            if ((Test-Path $orders) -and ($at = [IO.File]::GetLastWriteTimeUtc($orders)) -ne $last) {
                try { $order = [IO.File]::ReadAllText($orders, $utf8) | ConvertFrom-Json; $last = $at } catch { }   # Still being written
            }
            if (!$order) { Start-Sleep -Milliseconds 40; continue }
            $listen = [string]$order.listen
            if ($listen) { $held = Get-Date }
            if ($listening -and $listen -ne $question) { Finish }
            if ($listen -and $listen -ne $question) { $id = $listen; Listen $listen }    # One press opens the microphone once
            if (!$order.say) { Hush }
            elseif ($voices -and !$listening -and [string]$order.say.id -ne $said) {
                $said = [string]$order.say.id
                Hush
                Read-Aloud ([string]$order.say.text) ([string]$order.say.language)
            }
        } catch { Tell $id 'error' '' $_.Exception.Message }
    }
} finally {
    # Also after Ctrl+C
    if ($recording) { try { [ClaudeBridge.Sound]::Do('close cbvoice') } catch { } }
    Forget
    if ($ears) { $ears.Dispose() }
    if ($player) { $player.Stop() }
    Remove-Item (Join-Path $Folder 'voice-ready.json') -ErrorAction SilentlyContinue
}
