# WinTombstone

![Platform](https://img.shields.io/badge/Platform-Windows-0078D6?style=flat-square)
![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square)
![License](https://img.shields.io/badge/License-MIT-green?style=flat-square)

> Seamlessly **Tombstone** (Hibernate), **Freeze**, and **Suspend** your Windows applications until the moment you need them.

[🇨🇳 **阅读中文**](./README.md)

**WinTombstone** is a Windows performance optimization tool developed based on .NET 10. It automatically suspends (freezes) processes to save system resources and generates a **Tombstone Window** to enhance user interaction.

---

## 💡 Why WinTombstone is Necessary
* You're halfway through a game and need to do something else. Closing the game means a long restart time and losing unsaved progress; leaving it running in the background consumes power and hardware resources.
* Too many background programs cause your computer to lag. Some software is only needed temporarily; reopening it is a hassle, but running it in the background drains hardware resources.

## ✨ Core Features
* **Tombstone Window**: The frozen application window is hidden, replaced by a **Tombstone Window** that looks almost identical.
* **Smooth Interaction**: Single-click the Tombstone Window to immediately unfreeze and restore the original program, ensuring a seamless interaction experience.
* **Seamless Freezing**: Double-click the snowflake icon in the bottom-right corner of the Tombstone Window to quickly toggle the automatic freezing switch. The application will be seamlessly suspended after a timeout when running in the background.

## 📖 User Guide

### Quick Start
1.  Run `WinTombstone.exe`. The software will request administrator privileges.
2.  Bring the program you want to freeze to the foreground and press the default shortcut **`Ctrl + ~`**.
3.  The program is now added to the main interface list, and a Tombstone Window has been generated.
4.  Double-click the snowflake icon in the bottom-right corner of the Tombstone Window to quickly toggle the automatic freezing switch. The program will be seamlessly frozen after a 30-second timeout when in the background.
5.  When you need to use it, **single-click** the Tombstone Window, and the program instantly revives.

### Main Interface Features
* **List Management**: Supports drag-and-drop to reorder. Options on the right include: Freeze/Unfreeze program, Auto-Freeze Switch & Timeout, Delete.
* **Settings**
    * **Shortcut Key**: The default shortcut is **`Ctrl + ~`** and can be customized.
    * **Blacklist**: Set programs that are forbidden to freeze. Important Windows system processes cannot be frozen.
    * **Associated Freezing**: Supports setting associated processes. Suspending the main program will also suspend its related child processes. This is suitable for Android game emulators.
* **System Tray**: The software minimizes to the tray. **Right-click** the tray icon to completely exit the program.

## ❓ Q&A
* Why is a pure black Tombstone Window sometimes generated?
    * This happens because the program is minimized when it is being frozen, preventing a screenshot of the window from being taken. A black window is used as a compromise to ensure a good user experience (no window pop-up during automatic background freezing).
* Unable to freeze certain programs?
    * WinSCP cannot be frozen; the author has not yet found the reason.
* Unable to unfreeze?
    * You might have the secondary Settings/Instructions window open.
    * Try exiting the application, which will automatically unfreeze all programs.
    * Manually resume the program using [System Informer](https://www.systeminformer.com/).
    * Kill the frozen software.
* Other abnormal situations?
    * Close the software, delete the `settings.json` file in the same directory as the software, and then reopen the software.

## 🙌 Acknowledgements

This project gained valuable inspiration and help during development:

* 💡 **Inspiration**: Thanks to the [Suspend-Process-GUI](https://github.com/TomIsFat/Suspend-Process-GUI) project for providing the core idea.
* 🤖 **Assistance**: Thanks to **Gemini 3 Pro** for providing powerful support in architectural design and code optimization.

---
Copyright © 2025 WinTombstone Developers.