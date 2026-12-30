using System.Collections.Generic;

namespace ScholayGame
{
    /// The script that puts a new version in place on Windows, once the game has quit. No Unity in here: .github/scripts/windows-swap-test.ps1
    /// compiles this file and runs the script on a real Windows. ASCII only and relative to the game's folder, so that a folder with
    /// a Chinese name or a space is no matter. It runs from _update beside the game: _update/new has the new files, _update/old takes the old ones.
    public static class WindowsSwap
    {
        public static bool Takes(string name)
        {
            foreach (char c in name) if (!(c < 128 && char.IsLetterOrDigit(c)) && "._- ".IndexOf(c) < 0) return false;
            return name.Length > 0;
        }

        public static string Script(string[] names, int pid, string args)
        {
            var s = new List<string> { "@echo off", "setlocal", "set n=0",
                ":wait", $"tasklist /FI \"PID eq {pid}\" 2>nul | find \"{pid}\" >nul || goto gone",
                "set /a n+=1", "if %n% gtr 60 goto stuck", "ping -n 2 127.0.0.1 >nul", "goto wait",
                ":gone", "if exist _update\\old rmdir /s /q _update\\old", "mkdir _update\\old" };
            // a virus scanner may hold a file for a moment: each move is tried for half a minute
            for (int i = 0; i < names.Length; i++)
                s.AddRange(new[] { "set n=0", $":out{i}", $"if not exist \"{names[i]}\" goto in{i}", $"move /y \"{names[i]}\" \"_update\\old\\\" >nul 2>nul && goto in{i}",
                    "set /a n+=1", "if %n% gtr 15 goto undo", "ping -n 3 127.0.0.1 >nul", $"goto out{i}",
                    $":in{i}", "set n=0", $":try{i}", $"move /y \"_update\\new\\{names[i]}\" \".\\\" >nul 2>nul && goto next{i}",
                    "set /a n+=1", "if %n% gtr 15 goto undo", "ping -n 3 127.0.0.1 >nul", $"goto try{i}", $":next{i}" });
            s.AddRange(new[] { $"start \"\" \"ScholayGame.exe\" {args}", "set n=0", "set seen=0",
                // two minutes for its first page; a game that is running and only slow is left alone
                ":look", "if exist _update\\alive exit /b 0", "ping -n 2 127.0.0.1 >nul", "set /a n+=1", "if %n% gtr 120 exit /b 0",
                "tasklist /FI \"IMAGENAME eq ScholayGame.exe\" 2>nul | find /i \"ScholayGame.exe\" >nul && (set seen=1& goto look)",
                "if %seen%==0 if %n% lss 30 goto look",
                ":undo" });
            foreach (var name in names)
                s.AddRange(new[] { $"if not exist \"_update\\new\\{name}\" if exist \"{name}\" move /y \"{name}\" \"_update\\new\\\" >nul 2>nul", $"if exist \"_update\\old\\{name}\" move /y \"_update\\old\\{name}\" \".\\\" >nul 2>nul" });
            s.AddRange(new[] { $"start \"\" \"ScholayGame.exe\" {args}", "exit /b 1", ":stuck", "exit /b 1", "" });
            return string.Join("\r\n", s);
        }
    }
}
