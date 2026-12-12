Option Explicit
On Error Resume Next

' 1) Zero-process in-memory HTTP probe (GUI subsystem wscript.exe = 0 console windows, ~2ms)
Dim alive, http
alive = False

Set http = CreateObject("WinHttp.WinHttpRequest.5.1")
If Err.Number <> 0 Then
  Err.Clear
  Set http = CreateObject("MSXML2.ServerXMLHTTP.6.0")
End If

If Not (http Is Nothing) Then
  http.SetTimeouts 1000, 1000, 1500, 1500
  Err.Clear
  http.Open "GET", "http://127.0.0.1:50100/__agarmor_alive", False
  http.Send
  If Err.Number = 0 Then
    If http.Status >= 200 And http.Status < 500 Then
      alive = True
    End If
  End If
End If

If alive Then
  WScript.Quit 0
End If

' 2) Only when :50100 is actually down, spawn start-proxy.ps1 with SW_HIDE (0)
Err.Clear
Dim fso, scriptDir, kitDir, ps1Path, shell, cmd
Set fso = CreateObject("Scripting.FileSystemObject")
scriptDir = fso.GetParentFolderName(WScript.ScriptFullName)
kitDir = fso.GetParentFolderName(fso.GetParentFolderName(scriptDir))
ps1Path = fso.BuildPath(scriptDir, "start-proxy.ps1")

If fso.FileExists(ps1Path) Then
  Set shell = CreateObject("WScript.Shell")
  shell.CurrentDirectory = kitDir
  cmd = "powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File """ & ps1Path & """"
  shell.Run cmd, 0, False
End If

WScript.Quit 0
