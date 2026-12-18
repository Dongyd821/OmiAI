# Omi AI Robot 1.2.0

## Install and launch

Exit any running Omi instance, then run `OmiAI-Setup-1.2.0-English-win-x64.exe`. Follow the English setup wizard. The default installation is for the current user and does not require administrator privileges. Launch Omi from the desktop or Start menu.

Requirements: Windows 10/11 x64, .NET Framework 4.8, at least 6 GB free disk space. Recommended RAM: 16 GB; 32 GB preferred for offline voice generation. Python and the voice model are bundled.

This package includes an English application interface, menus, settings, local replies and cached interaction speech. AI replies default to English unless another language is requested. User messages and synchronized desktop logs are displayed in their original language. Dictation prefers an installed English recognizer.

## Character and interaction

Drag the character to move it. Double-click to chat. Right-click for settings, meditation, view controls and exit. Shift-drag changes the viewing angle; the mouse wheel changes scale. The built-in appearance is the currently selected fairy image.

To use your own image, choose **Change Appearance** from the right-click or chat menu. Click **Choose Image** (Choose Image), preview the result, then **Save** (Save). **Restore Default** restores the bundled fairy after saving. **Cancel** cancels. PNG, JPG/JPEG, BMP and the first GIF frame are supported. Transparent PNG works best. Images retain their aspect ratio; no automatic background removal is performed. Custom images are copied into the current user's local settings folder.

## Chat and voice

Chat supports compatible Responses or Chat Completions services. Configure the endpoint, model and your own API key in **Connection Settings**. Without an AI service, basic greetings and time/date responses work locally.

**Voice Settings** opens voice settings. Local reference-voice generation works offline using the CPU, with synthesis delays for arbitrary text. Fixed interaction audio is cached and triggers the matching animation when playback starts. Windows voices are also available. **Stop Speaking** stops speech. Microphone input is converted to text for review before sending and requires a Windows English recognizer.

## Desktop task synchronization

**Select Desktop Conversation** selects a Codex conversation JSONL file from its local sessions folder. **Desktop Task Progress and Results** shows public progress and final results. Synchronization does not include internal reasoning or tool output. Choose a new source if the original log is moved or deleted. This feature requires Codex; other local interactions do not.

## Privacy and uninstall

Offline audio processing stays on the computer. AI chat text is sent to the configured AI service. API keys are encrypted with Windows DPAPI for the current user. Setup contains no personal keys or conversation logs.

Exit Omi using **Exit Omi**, then uninstall from Windows Installed Apps or the Start menu. User settings and custom images in `%LOCALAPPDATA%\XiaoBanPet` are preserved. No automatic startup entry is created.

The application and installer are not commercially code-signed. Use the supplied SHA256 checksum to check the downloaded installer. The character is a 2.5D image with motion effects, not a fully rigged 3D model.
