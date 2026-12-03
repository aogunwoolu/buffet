# Starts a Debug build of Buffet and saves a picture of its window, for checking the layout.
# pwsh tools/shot.ps1 -Out shot.png [-Theme light|dark] [-Flyout]
param([string]$Out = (Join-Path $env:TEMP 'buffet-shot.png'), [string]$Theme = '', [switch]$Flyout, [int]$Wait = 6)

Add-Type -AssemblyName System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class W {
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr FindWindow(string c, string t);
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr l);
  [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  // The biggest visible window the process owns. The tray menu isn't in the taskbar, so it never counts as a main window.
  public static IntPtr Find(int pid) {
    IntPtr best = IntPtr.Zero; long area = 0;
    EnumWindows((h, l) => { int p; GetWindowThreadProcessId(h, out p); RECT r;
      if (p == pid && IsWindowVisible(h) && GetWindowRect(h, out r)) { long a = (long)(r.R - r.L) * (r.B - r.T); if (a > area) { area = a; best = h; } }
      return true; }, IntPtr.Zero);
    return best;
  }
  [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int s);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
}
'@

$exe = Join-Path $PSScriptRoot '..\src\Buffet\bin\Debug\net10.0-windows\Buffet.exe'
Get-Process Buffet -ErrorAction SilentlyContinue | Stop-Process -Force
if ($Theme) { $env:BUFFET_PREVIEW_THEME = $Theme }
if ($Flyout) { $env:BUFFET_PREVIEW_FLYOUT = '1' }
$p = Start-Process $exe -PassThru
Start-Sleep -Seconds $Wait
$h = [W]::Find($p.Id)
# The tray menu closes when it loses focus, so only bring the main window forward.
if (-not $Flyout) { [W]::SetForegroundWindow($h) | Out-Null }
Start-Sleep -Milliseconds 600
$r = New-Object W+RECT
[W]::DwmGetWindowAttribute($h, 9, [ref]$r, 16) | Out-Null   # DWMWA_EXTENDED_FRAME_BOUNDS
$bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size)
$bmp.Save($Out)
$p | Stop-Process -Force
"$Out  $($bmp.Width)x$($bmp.Height)"
