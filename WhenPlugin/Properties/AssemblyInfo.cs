// -----------------------------------------------------------------------------
// Plugin manifest. NINA reads these attributes at load time to populate the
// "Plugins" view in the Options UI: title, description, license, screenshots,
// minimum NINA version it will tolerate, and so on. The values are reproduced
// verbatim from the original WhenPlugin.dll metadata so the rebuilt assembly
// is indistinguishable from the original at the manifest level.
// -----------------------------------------------------------------------------

using System.Reflection;
using System.Runtime.InteropServices;

[assembly: Guid("9075c999-dacb-4c24-9e14-b696a1ac9e89")]

[assembly: AssemblyVersion("3.29.0.3")]
[assembly: AssemblyFileVersion("3.29.0.3")]

[assembly: AssemblyTitle("Sequencer Powerups")]
[assembly: AssemblyDescription("Get the most out of the Advanced Sequencer!")]
[assembly: AssemblyCompany("Marc Blank")]
[assembly: AssemblyProduct("When")]
[assembly: AssemblyCopyright("Copyright © 2023-5 Marc Blank")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyTrademark("")]

// Plugin metadata consumed by NINA's plugin browser.
[assembly: AssemblyMetadata("MinimumApplicationVersion", "3.2.0.9001")]
[assembly: AssemblyMetadata("License", "MPL-2.0")]
[assembly: AssemblyMetadata("LicenseURL", "https://www.mozilla.org/en-US/MPL/2.0/")]
[assembly: AssemblyMetadata("Repository", "https://github.com/marcblank/nina.plugin.when")]
[assembly: AssemblyMetadata("Tags", "Sequencer,Utility,Powerups,Constants,Variables,Expressions,Safety,Interrupt,If,When")]
[assembly: AssemblyMetadata("FeaturedImageURL", "https://github.com/marcblank/nina.plugin.when/blob/newdevelop/images/Powerups.png?raw=true")]
[assembly: AssemblyMetadata("ScreenshotURL", "https://bitbucket.org/zorkmid/nina.plugin.when/downloads/LoopWhile.png")]
[assembly: AssemblyMetadata("AltScreenshotURL", "https://1drv.ms/u/s!AjBSqKNCEWOTgfIGHf3eIXv2hZfYAw?e=LLHMJF")]
[assembly: AssemblyMetadata("LongDescription", "## This plugin contains a variety of useful instructions that enhance the power of the Advanced Sequencer.  The set of these instructions is expected to increase over time; consider them 'utility' instructions.  Many of these instructions allow you to take arbitrary sets of actions when specific circumstances arise; you specify these actions by dragging instructions into place, just as you would to create any instruction set or template.\r\n\r\n## Among the more powerful Powerups are those related to Constants, Variables, and Expressions, and the Template by Reference instruction.\r\n\r\n\r\n# Complete documentation for Sequencer Powerups is at [Powerups Docs](https://marcblank.github.io)\r\n\r\n## Comments, suggestions, bug reports, etc. are welcomed!  Contact me by DM @chatter on the NINA Discord server, or post in the #sequencer-powerups channel.\r\n")]

[assembly: ComVisible(false)]
