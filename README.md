[Download Windows Installer](https://github.com/Dongyd821/OmiAI/releases/latest) | [Build Status](https://github.com/Dongyd821/OmiAI/actions)

<img width="500" height="664" alt="微信图片_20261217114613_35_3" src="https://github.com/user-attachments/assets/332640fc-c5ac-4a33-8b1d-562269184c6c" />

GitHub Releases provide the **Standard Edition** with Windows voices. Python and the optional Qwen reference-voice resources require separate setup. See [release notes](docs/RELEASE-NOTES.md).

# Omi AI Robot — English Edition

Windows desktop companion with a 2.5D character, image-based appearance customization, AI chat, speech input, Windows text-to-speech, local reference-voice synthesis and Codex desktop task progress display.

## Build the application

Requirements: Windows 10/11 x64 and .NET Framework 4.8. Run PowerShell in the repository:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\DesktopPet.exe
```

No Python installation is needed for basic desktop interaction or Windows voices. Configure your own AI endpoint, model and API key in **Connection Settings**. Keys are encrypted for the current Windows user.

## Optional local reference voice

Use Python 3.12 and the versions in `local-voice/requirements-lock.txt`. Download `Qwen/Qwen3-TTS-12Hz-0.6B-Base`, including its `speech_tokenizer` subfolder, to `local-voice/models/Qwen3-TTS-12Hz-0.6B-Base`. Supply your own reference audio as `local-voice/reference.mp3`.

```powershell
py -3.12 -m venv local-voice/.venv
local-voice/.venv/Scripts/python.exe -m pip install -r local-voice/requirements-lock.txt
local-voice/.venv/Scripts/python.exe local-voice/prepare-interactions.py
```

`LocalVoice.cs` detects either `local-voice/runtime/python.exe` (packaged runtime) or `local-voice/.venv/Scripts/python.exe`. Model inference is offline; model download is a separate preparation step. CPU generation can take time. Fixed interaction audio is cached. English dictation needs a Windows English speech recognizer.

## Build the full installer

Install Inno Setup 6.7.4 and prepare the offline voice model, your reference audio and cached interaction lines as above. Then run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\packaging\build-installer.ps1 -PythonBase 'C:\Path\To\Python312' -SitePackages 'C:\Path\To\VoiceVenv\Lib\site-packages' -Iscc 'C:\Path\To\ISCC.exe'
```

The script stages a standalone Python runtime, application, model and documentation, then compiles `dist/OmiAI-Setup-1.2.0-English-win-x64.exe`. Run it from a clean staging directory. The full offline installer is about 2.2 GB and is not stored in Git.

## Validation

```powershell
.\DesktopPet.exe --self-test
.\DesktopPet.exe --ui-smoke
.\DesktopPet.exe --appearance-test
.\DesktopPet.exe --english-ui-test
.\DesktopPet.exe --interaction-audio-test
```

Voice-related checks require prepared local audio/model resources. Test results are written beside the executable. Stop the normal application before checks that require its instance mutex. UI smoke checks use an independent test mutex. User messages and selected desktop conversation content retain their original language.

## Source layout

- `DesktopPet.cs`, `Pet.xaml`: desktop UI, AI connection and character rendering.
- `Appearance.cs`: choose, preview, save and restore a character image.
- `Voice.cs`, `LocalVoice.cs`: recognition, synthesis and audio/animation synchronization.
- `ClientSync.cs`, `DesktopProgress.cs`: local Codex configuration and public task progress.
- `ResponseStream.cs`: Responses stream parsing.
- `local-voice/`: offline worker and cache preparation scripts.
- `packaging/`: English Inno Setup definition and staging script.

## Privacy and third-party components

Personal settings, API keys, Codex logs, generated audio, the Python runtime and model weights are excluded. AI chat sends text and relevant history to the configured service. Offline voice stays local. Do not commit credentials or reference audio you cannot redistribute.

Qwen3-TTS is provided under its upstream Apache-2.0 license; Python and other dependencies retain their own licenses. Bundled character artwork was supplied for this project. No additional redistribution license for the application or artwork is granted here. Supply third-party license notices when distributing a full installer.

See [User Guide](docs/User-Guide.md).
