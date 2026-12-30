using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace ScholayGame
{
    /// One line of a record, built by hand: no reflection, nothing that can stall a frame.
    internal sealed class Json
    {
        readonly StringBuilder s = new StringBuilder(512);
        bool comma;

        internal static Json Line(string type) => new Json().Open('{').Add("t", type);

        internal Json Open(char bracket) { Comma(); s.Append(bracket); comma = false; return this; }
        internal Json Open(string key, char bracket) { Key(key); s.Append(bracket); comma = false; return this; }
        internal Json Close(char bracket) { s.Append(bracket); comma = true; return this; }
        internal Json Add(string key, string value) { Key(key); Text(value); comma = true; return this; }
        internal Json Add(string key, long value) { Key(key); s.Append(value); comma = true; return this; }
        internal Json Add(string key, float value) { Key(key); Number(value); comma = true; return this; }
        internal Json Add(string key, bool value) { Key(key); s.Append(value ? "true" : "false"); comma = true; return this; }
        internal Json Add(string value) { Comma(); Text(value); comma = true; return this; }
        internal Json Add(long value) { Comma(); s.Append(value); comma = true; return this; }
        internal Json Add(float value) { Comma(); Number(value); comma = true; return this; }
        internal string End() => s.Append('}').ToString();

        void Comma() { if (comma) s.Append(','); comma = false; }
        void Key(string key) { Comma(); Text(key); s.Append(':'); }
        void Number(float v) =>
            s.Append(float.IsNaN(v) || float.IsInfinity(v) ? "0" : v.ToString("0.##", CultureInfo.InvariantCulture));
        void Text(string v)
        {
            s.Append('"');
            foreach (char c in v ?? "")
                if (c == '"' || c == '\\') s.Append('\\').Append(c);
                else if (c < ' ' || c == '\u2028' || c == '\u2029') s.Append(' ');
                else s.Append(c);
            s.Append('"');
        }
    }

    /// The record files on this machine (游玩记录): <save directory>/records/<run>-<h|g1…>.jsonl, one JSON object a line, written
    /// by a thread of its own and flushed to the disk line by line, so a crash or a power cut costs at most the last lines.
    /// A run continued later goes on in the same file. Beside each, <name>.sent holds how many bytes the server already has.
    internal static class RecordFile
    {
        internal const int Keep = 50;
        const long MaxBytes = 8L << 20;   // the server takes no more

        static readonly Queue<(string path, string line)> waiting = new Queue<(string, string)>();
        static readonly AutoResetEvent more = new AutoResetEvent(false);
        static Thread writer;
        static volatile bool busy;

        internal static string Folder => Path.Combine(LanProgress.DataPath, "records");

        internal static void Write(string path, string line)
        {
            lock (waiting)
            {
                if (waiting.Count > 2000) return;   // the disk does not take them: better a hole than a full memory
                waiting.Enqueue((path, line));
                if (writer == null)
                {
                    writer = new Thread(Run) { IsBackground = true, Name = "play records", Priority = ThreadPriority.BelowNormal };
                    writer.Start();
                }
            }
            more.Set();
        }

        static void Run()
        {
            while (true)
            {
                more.WaitOne();
                while (true)
                {
                    (string path, string line)[] batch;
                    lock (waiting) { batch = waiting.ToArray(); waiting.Clear(); busy = batch.Length > 0; }
                    if (batch.Length == 0) break;
                    foreach (var of in batch.GroupBy(b => b.path))
                    {
                        try
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(of.Key));
                            using var file = new FileStream(of.Key, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                            if (file.Length > MaxBytes) continue;
                            // a line cut off by a crash must not swallow the next one
                            var bytes = Encoding.UTF8.GetBytes(string.Join("\n", of.Select(b => b.line)) + "\n");
                            file.Write(bytes, 0, bytes.Length);
                            file.Flush(true);
                        }
                        catch (Exception) { }   // a full or locked disk is no reason to disturb the game
                    }
                    busy = false;
                }
            }
        }

        /// Everything written so far is on the disk (or `ms` went by).
        internal static void Settle(int ms)
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < until)
            {
                lock (waiting) if (waiting.Count == 0 && !busy) return;
                Thread.Sleep(5);
            }
        }

        /// The files here, the newest first; past the 50th they go.
        internal static List<FileInfo> Files(bool prune)
        {
            var dir = new DirectoryInfo(Folder);
            if (!dir.Exists) return new List<FileInfo>();
            var all = dir.GetFiles("*.jsonl").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            if (prune)
                foreach (var old in all.Skip(Keep)) { old.Delete(); File.Delete(old.FullName + ".sent"); }
            return all.Take(Keep).ToList();
        }
    }
}
