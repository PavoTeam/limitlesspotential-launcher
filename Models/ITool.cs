/**
MIT License

Copyright (c) 2026 Mikk155

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
**/

namespace Launcher.Models;

internal interface ITool
{
	/// <summary>
	/// Argument name used to trigger this tool from CLI (e.g. "helloworld", invoked as "--helloworld" or "helloworld").
	/// </summary>
	/// <returns>Null if it's UI specific.</returns>
	string? GetCLIName();

	/// <summary>
	/// Name used in the UI tools tab.
	/// </summary>
	string GetName();

	/// <summary>
	/// Short description shown in help/tooltip.
	/// </summary>
	string GetDescription();

	/// <summary>
	/// Labels where this option relies on. e.g. [ "Convert", "Config" ] nests as Convert -> Config -> GetName().
	/// Empty or null means root.
	/// </summary>
	string[]? GetLabel();

	/// <summary>
	/// Optional CLI parameters / UI options of this tool.
	/// </summary>
	/// <returns>Null if the tool takes no arguments; otherwise one <see cref="ToolArgument"/> per parameter.</returns>
	ToolArgument[]? GetArguments();

	/// <summary>
	/// Execute the tool. args contains the tool arguments (CLI: arguments after the tool name; UI: options built by the panel).
	/// In UI this runs async in a moveable popup; closing the popup cancels the token.
	/// </summary>
	/// <returns>Any return code of your choice (0 = success).</returns>
	Task<int> Execute( LauncherApp app, string[] args, CancellationToken cancellationToken );
}
