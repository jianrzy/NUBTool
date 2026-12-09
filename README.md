# NUBTool
GUI-based Namco nuSound Archive Utility.

![Downloads](https://img.shields.io/github/downloads/XyLe-GBP/NUBTool/total.svg)
[![GitHub (pre-)release](https://img.shields.io/github/release/XyLe-GBP/NUBTool/all.svg)](https://github.com/XyLe-GBP/NUBTool/releases)

Utility tool to convert Namco nuSound(.NUB) to Wave(.WAV) sound.  

Or convert Wave sound to Namco nuSound.  

**Download:**
[Release build](https://github.com/XyLe-GBP/NUBTool/releases)

[.NET Desktop Runtime 7.0](https://dotnet.microsoft.com/download/dotnet/7.0)

## Multi-stream NUB

Some NUB files (sound banks, e.g. `ENGINE.nub`) hold hundreds of streams.
Opening one shows a list of its streams. Double-click a stream (or press
Enter) to listen to it, then extract the selected streams or all of them
to WAV files in a `<name>_streams` folder. The PCM byte order (some banks
store big-endian samples, which sound like noise if read the other way) is
detected automatically and can be switched with the "Big-endian PCM" box.
Editing individual streams inside NUBTool is not supported.

## Details

nuSound is used in games made by Namco.
Currently supported games include:

- Wangan Midnight Maximum Tune (AC)
- Taiko no Tatsujin (under development)

**This tool is provided in good faith, developed personally as a hobby.**  
**The creator assumes no responsibility for any damage caused by the use of this tool.**

**Supported Language**

- English
- Japanese (under development)

**System**

This application does not support x86 (32 bit).  
(If you need x86 for some reason, please build it from the C# source code)

## License

MIT