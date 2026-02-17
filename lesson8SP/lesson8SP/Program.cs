using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using System.Collections.Generic;

class Program
{
    static Mutex mutex;
    static CancellationTokenSource cts = new CancellationTokenSource();
    static ManualResetEventSlim pauseEvent = new ManualResetEventSlim(true);

    static ConcurrentDictionary<string, int> wordStats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    static ConcurrentBag<string> reportLines = new ConcurrentBag<string>();

    static int filesProcessed = 0;
    static int filesWithForbidden = 0;

    static void Main(string[] args)
    {
     
        mutex = new Mutex(true, "ForbiddenScannerApp", out bool created);
        if (!created)
        {
            Console.WriteLine("Application is already running.");
            return;
        }

        bool noUi = args.Contains("--noui");

        // Input forbidden words
        Console.WriteLine("Enter forbidden words (comma separated) OR path to file:");
        string input = Console.ReadLine();
        HashSet<string> forbiddenWords = LoadForbiddenWords(input);
        if (forbiddenWords.Count == 0)
        {
            Console.WriteLine("No forbidden words found.");
            return;
        }

        // Output folder
        Console.WriteLine("Enter output folder path:");
        string outputDir = Console.ReadLine();
        Directory.CreateDirectory(outputDir);

      
        Task.Run(() => ControlKeys());

 
        string[] drives = { @"/Users/valery/Desktop/С#/lesson8SP/lesson8SP/TestScan" }; 
    

        ParallelOptions options = new ParallelOptions
        {
            CancellationToken = cts.Token,
            MaxDegreeOfParallelism = Environment.ProcessorCount
        };

        try
        {
            Parallel.ForEach(drives, options, drive =>
            {
                ScanDirectory(drive, forbiddenWords, outputDir, options.CancellationToken);
            });
        }
        catch (OperationCanceledException) { }

     
        GenerateReport(outputDir);

        Console.WriteLine("\nFinished.");
        Console.WriteLine($"Files scanned: {filesProcessed}");
        Console.WriteLine($"Files with forbidden words: {filesWithForbidden}");
    }

    static HashSet<string> LoadForbiddenWords(string input)
    {
        HashSet<string> words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (File.Exists(input))
        {
            foreach (var line in File.ReadAllLines(input))
                words.Add(line.Trim());
        }
        else
        {
            foreach (var w in input.Split(','))
                words.Add(w.Trim());
        }

        return words;
    }

    static void ScanDirectory(string path, HashSet<string> forbiddenWords, string outputDir, CancellationToken token)
    {
        pauseEvent.Wait(token);

        try
        {
            foreach (var file in Directory.GetFiles(path))
            {
                pauseEvent.Wait(token);
                token.ThrowIfCancellationRequested();

                Interlocked.Increment(ref filesProcessed);
                ProcessFile(file, forbiddenWords, outputDir);
                DrawProgress();
            }

            foreach (var dir in Directory.GetDirectories(path))
            {
                ScanDirectory(dir, forbiddenWords, outputDir, token);
            }
        }
        catch { } 
    }

    static void ProcessFile(string filePath, HashSet<string> forbiddenWords, string outputDir)
    {
        string text;
        try
        {
            text = File.ReadAllText(filePath);
        }
        catch { return; }

        int replacements = 0;
        string censored = text;

        foreach (var word in forbiddenWords)
        {
            int count = censored.Split(new string[] { word }, StringSplitOptions.None).Length - 1;
            if (count > 0)
            {
                replacements += count;
                censored = censored.Replace(word, "❤️❤️❤️", StringComparison.OrdinalIgnoreCase);
                wordStats.AddOrUpdate(word, count, (_, v) => v + count);
            }
        }

        if (replacements > 0)
        {
            Interlocked.Increment(ref filesWithForbidden);

            string name = Path.GetFileName(filePath);
            File.Copy(filePath, Path.Combine(outputDir, name), true);
            File.WriteAllText(Path.Combine(outputDir, "censored_" + name), censored);

            FileInfo fi = new FileInfo(filePath);
            reportLines.Add($"{filePath} | {fi.Length} bytes | replacements: {replacements}");
        }
    }

    static void DrawProgress()
    {
        Console.CursorLeft = 0;
        Console.Write($"Scanned: {filesProcessed} | Found: {filesWithForbidden}");
    }

    static void GenerateReport(string outputDir)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== REPORT ===");

        foreach (var line in reportLines)
            sb.AppendLine(line);

        sb.AppendLine("\nTop 10 forbidden words:");
        foreach (var kv in wordStats.OrderByDescending(x => x.Value).Take(10))
            sb.AppendLine($"{kv.Key} : {kv.Value}");

        File.WriteAllText(Path.Combine(outputDir, "report.txt"), sb.ToString());
    }

    static void ControlKeys()
    {
        while (!cts.IsCancellationRequested)
        {
            var key = Console.ReadKey(true).Key;

            if (key == ConsoleKey.P)
            {
                pauseEvent.Reset();
                Console.WriteLine("\nPaused");
            }
            if (key == ConsoleKey.R)
            {
                pauseEvent.Set();
                Console.WriteLine("\nResumed");
            }
            if (key == ConsoleKey.S)
            {
                cts.Cancel();
                Console.WriteLine("\nStopped");
            }
        }
    }
}

