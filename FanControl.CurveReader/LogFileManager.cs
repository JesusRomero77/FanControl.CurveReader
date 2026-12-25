using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace FanControl.CurveReader
{
    internal static class LogFileManager
    {
        private const int EndOfLogMarkerWidth = 37;
        private const long MaxLogSize = 100L * 1024L * 1024L;
        private const double SizeAfterPurge = 0.8;

        private static readonly FileInfo _logFile = new FileInfo(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FanControl", "CurveReader.log"));

        // Construye una cabecera: el título centrado entre signos "=" hasta el ancho indicado.
        public static string BuildHeader(string title, int width)
        {
            int fill = Math.Max(2, width - title.Length - 2);
            int left = fill / 2;
            return new string('=', left) + " " + title + " " + new string('=', fill - left);
        }

        public static string GetEndOfLogMarker()
        {
            return BuildHeader(Translator.Translate(TextId.EndOfLog), EndOfLogMarkerWidth);
        }

        // Quita la marca de fin de log de una sesión anterior, en cualquier idioma.
        public static void RemoveEndOfLogMarker()
        {
            _logFile.Refresh();
            if (!_logFile.Exists) return;

            string[] lines = File.ReadAllLines(_logFile.FullName);
            if (!lines.Any(IsEndOfLogMarker)) return;

            File.WriteAllLines(_logFile.FullName, lines.Where(line => !IsEndOfLogMarker(line)));
        }

        // Añade texto al log; si se pasaría del tamaño máximo, antes purga lo más antiguo.
        public static void WriteLog(string text)
        {
            Directory.CreateDirectory(_logFile.DirectoryName);
            _logFile.Refresh();

            if (!_logFile.Exists)
            {
                File.WriteAllText(_logFile.FullName, text);
                return;
            }

            long newTextSize = Encoding.UTF8.GetByteCount(text);
            if (_logFile.Length + newTextSize <= MaxLogSize)
            {
                File.AppendAllText(_logFile.FullName, text);
                return;
            }

            WriteWithPurge(text, newTextSize);
        }

        private static bool IsEndOfLogMarker(string line)
        {
            string trimmed = line.Trim();
            foreach (string title in Translator.GetTextInAllLanguages(TextId.EndOfLog))
                if (trimmed == BuildHeader(title, EndOfLogMarkerWidth)) return true;

            return false;
        }

        // Borra en memoria los registros más antiguos y reescribe el archivo una sola vez.
        private static void WriteWithPurge(string text, long newTextSize)
        {
            string[] lines = File.ReadAllLines(_logFile.FullName);
            long currentSize = _logFile.Length;
            long targetSize = (long)(MaxLogSize * SizeAfterPurge) - newTextSize;

            // Una sola pasada desde el principio hasta liberar el espacio necesario.
            for (int i = 0; i < lines.Length && currentSize > targetSize; i++)
            {
                if (!lines[i].StartsWith("[")) continue;

                currentSize -= Encoding.UTF8.GetByteCount(lines[i] + Environment.NewLine);
                lines[i] = null;
            }

            RemoveSummariesWithoutRecords(lines);

            // Escribe lo que queda, sin huecos grandes de líneas en blanco.
            using (StreamWriter writer = new StreamWriter(_logFile.FullName, false))
            {
                bool contentStarted = false;
                int blankRun = 0;

                foreach (string line in lines)
                {
                    if (line == null) continue;

                    blankRun = string.IsNullOrWhiteSpace(line) ? blankRun + 1 : 0;
                    if ((!contentStarted && blankRun > 0) || blankRun > 2) continue;

                    contentStarted = true;
                    writer.WriteLine(line);
                }

                writer.Write(text);
            }
        }

        // Borra los resúmenes de perfil que se han quedado sin registros (el último se conserva).
        private static void RemoveSummariesWithoutRecords(string[] lines)
        {
            var blocks = new List<(int First, int Last)>();
            int first = 0;
            int equalsCount = 0;

            // Localiza cada resumen: desde su primera línea "=" hasta la tercera.
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] == null || !lines[i].StartsWith("=") || IsEndOfLogMarker(lines[i])) continue;

                if (equalsCount == 0) first = i;
                if (++equalsCount < 3) continue;

                blocks.Add((first, i));
                equalsCount = 0;
            }

            for (int b = 0; b < blocks.Count - 1; b++)
            {
                bool hasRecords = false;
                for (int i = blocks[b].Last + 1; i < blocks[b + 1].First && !hasRecords; i++)
                    hasRecords = lines[i] != null && lines[i].StartsWith("[");

                if (hasRecords) continue;

                for (int i = blocks[b].First; i <= blocks[b].Last; i++)
                    lines[i] = null;
            }
        }
    }
}