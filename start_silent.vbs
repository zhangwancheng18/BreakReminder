Set fso = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
exe = dir & "\dist\BreakReminder.exe"
shell.Run """" & exe & """ --minimized", 0, False
