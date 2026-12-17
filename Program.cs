using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Parsing;
using System.IO;
using System.Linq;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;

var extensionsByLanguage = new Dictionary<string, string[]>(
    StringComparer.OrdinalIgnoreCase)
{
    ["cs"] = new[] { ".cs" },
    ["py"] = new[] { ".py", ".pyw" },
    ["js"] = new[] { ".js", ".jsx", ".mjs", ".cjs" },
    ["ts"] = new[] { ".ts", ".tsx", ".mts", ".cts" },
    ["java"] = new[] { ".java" },
    ["c"] = new[] { ".c", ".h" },
    ["cpp"] = new[] { ".cpp", ".cc", ".cxx", ".h", ".hpp" },
    ["html"] = new[] { ".html", ".htm" },
    ["css"] = new[] { ".css", ".scss", ".sass", ".less" },
    ["sql"] = new[] { ".sql" },
    ["go"] = new[] { ".go" },
    ["rs"] = new[] { ".rs" },
    ["php"] = new[] { ".php" },
    ["rb"] = new[] { ".rb" },
    ["kt"] = new[] { ".kt", ".kts" },
    ["swift"] = new[] { ".swift" },
    ["vb"] = new[] { ".vb" },
    ["fs"] = new[] { ".fs", ".fsi", ".fsx" },
    ["sh"] = new[] { ".sh", ".bash" },
    ["ps1"] = new[] { ".ps1", ".psm1" }
};

string supportedLanguages = string.Join(", ", extensionsByLanguage.Keys);

var excludedDirectories = new HashSet<string>(
    StringComparer.OrdinalIgnoreCase)
{
    "bin", "obj", "debug", "release", ".git", ".vs",
    "node_modules", "dist", "build", "__pycache__", ".venv"
};

var languageOption = new Option<string[]>("--language", "-l")
{
    Description = $"שפות לבחירה: {supportedLanguages}, all",
    Required = true,
    Arity = ArgumentArity.OneOrMore,
    AllowMultipleArgumentsPerToken = true
};

var outputOption = new Option<string>("--output", "-o")
{
    Description = "שם קובץ הפלט או נתיב מלא",
    DefaultValueFactory = _ => "bundle.txt"
};

var noteOption = new Option<bool>("--note", "-n")
{
    Description = "הוספת נתיב יחסי לפני כל קובץ"
};

var sortOption = new Option<string>("--sort", "-s")
{
    Description = "מיון לפי שם (name) או סיומת (type)",
    DefaultValueFactory = _ => "name"
};

var removeEmptyLinesOption = new Option<bool>("--remove-empty-lines", "-r")
{
    Description = "הסרת שורות ריקות ושורות שמכילות רק רווחים"
};

var authorOption = new Option<string?>("--author", "-a")
{
    Description = "שם המחבר שיופיע בראש קובץ הפלט"
};

var bundleCommand = new Command("bundle", "איחוד קבצי קוד לקובץ אחד");
bundleCommand.Options.Add(languageOption);
bundleCommand.Options.Add(outputOption);
bundleCommand.Options.Add(noteOption);
bundleCommand.Options.Add(sortOption);
bundleCommand.Options.Add(removeEmptyLinesOption);
bundleCommand.Options.Add(authorOption);

bundleCommand.SetAction(result => Execute(() =>
{
    var languages = result.GetValue(languageOption) ?? Array.Empty<string>();

    CreateBundle(
        languages,
        result.GetValue(outputOption) ?? "bundle.txt",
        result.GetValue(noteOption),
        result.GetValue(sortOption) ?? "name",
        result.GetValue(removeEmptyLinesOption),
        result.GetValue(authorOption));
}));

var createRspCommand = new Command("create-rsp", "יצירת קובץ תגובה לפקודת bundle");
createRspCommand.SetAction(_ => Execute(CreateResponseFile));

var root = new RootCommand("כלי שורת פקודה לאיחוד קבצי קוד");
root.Subcommands.Add(bundleCommand);
root.Subcommands.Add(createRspCommand);

return root.Parse(args).Invoke();

void CreateBundle(
    string[] languages,
    string output,
    bool note,
    string sort,
    bool removeEmptyLines,
    string? author)
{
    HashSet<string> extensions = GetExtensions(languages);
    sort = ValidateSort(sort);
    ValidateAuthor(author);

    string sourceDirectory = Directory.GetCurrentDirectory();
    string outputPath = GetOutputPath(output);
    var pathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    var matchingFiles = EnumerateSourceFiles(sourceDirectory)
        .Where(path => !string.Equals(path, outputPath, pathComparison))
        .Where(path => extensions.Contains(Path.GetExtension(path)));

    var sortedFiles = sort == "type"
        ? matchingFiles
            .OrderBy(path => Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
            .ThenBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
        : matchingFiles
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);

    string[] files = sortedFiles
        .ThenBy(path => path, StringComparer.Ordinal)
        .ToArray();

    if (files.Length == 0)
    {
        throw new ArgumentException("לא נמצאו קבצי קוד בשפות שבחרת.");
    }

    // כותבים תחילה לקובץ זמני, כדי ששגיאת קריאה לא תפגע במארז קיים.
    string tempPath = Path.Combine(
        Path.GetDirectoryName(outputPath)!,
        $"{Guid.NewGuid():N}.tmp");

    try
    {
        using (var writer = new StreamWriter(tempPath, false, Encoding.UTF8))
        {
            if (!string.IsNullOrWhiteSpace(author))
            {
                writer.WriteLine($"// Author: {author}");
            }

            foreach (string file in files)
            {
                if (note)
                {
                    string relativePath = Path.GetRelativePath(sourceDirectory, file);
                    writer.WriteLine($"// Source: {relativePath}");
                }

                foreach (string line in File.ReadLines(file))
                {
                    if (!removeEmptyLines || !string.IsNullOrWhiteSpace(line))
                    {
                        writer.WriteLine(line);
                    }
                }
            }
        }

        File.Move(tempPath, outputPath, overwrite: true);
    }
    finally
    {
        File.Delete(tempPath);
    }

    Console.WriteLine($"נארזו {files.Length} קבצים לתוך {outputPath}");
}

void CreateResponseFile()
{
    string[] languages = Ask($"שפות לבחירה ({supportedLanguages}, all)")
        .Split(new[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries)
        .Select(language => language.ToLowerInvariant())
        .ToArray();

    GetExtensions(languages);

    string output = Ask("שם או נתיב קובץ הפלט", "bundle.txt");
    GetOutputPath(output);

    bool note = AskYesNo("להוסיף הערת מקור");
    string sort = ValidateSort(Ask("מיון לפי שם (name) או סיומת (type)", "name"));
    bool removeEmptyLines = AskYesNo("להסיר שורות ריקות");

    string author = Ask("שם המחבר, אפשר להשאיר ריק");
    ValidateAuthor(author);

    string responsePath = GetOutputPath(Ask("שם או נתיב קובץ התגובה", "bundle.rsp"));

    if (Path.GetRelativePath(responsePath, GetOutputPath(output)) == ".")
    {
        throw new ArgumentException("קובץ התגובה וקובץ הפלט צריכים נתיבים שונים.");
    }

    var lines = new List<string>
    {
        "bundle",
        $"--language {string.Join(" ", languages)}",
        $"--output {QuoteResponseValue(output)}",
        $"--sort {sort}"
    };

    if (note)
    {
        lines.Add("--note");
    }

    if (removeEmptyLines)
    {
        lines.Add("--remove-empty-lines");
    }

    if (!string.IsNullOrWhiteSpace(author))
    {
        lines.Add($"--author {QuoteResponseValue(author)}");
    }

    using (var stream = new FileStream(responsePath, FileMode.CreateNew))
    using (var writer = new StreamWriter(stream, Encoding.UTF8))
    {
        foreach (string line in lines)
        {
            writer.WriteLine(line);
        }
    }

    Console.WriteLine($"נוצר קובץ תגובה: {responsePath}");
}

HashSet<string> GetExtensions(string[] languages)
{
    if (languages.Length == 0)
    {
        throw new ArgumentException("יש לבחור לפחות שפה אחת.");
    }

    bool all = languages.Contains("all", StringComparer.OrdinalIgnoreCase);
    if (all && languages.Length != 1)
    {
        throw new ArgumentException("בחרי all בפני עצמו או רשימה של שפות.");
    }

    var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    if (all)
    {
        extensions.UnionWith(extensionsByLanguage.Values.SelectMany(value => value));
        return extensions;
    }

    foreach (string language in languages)
    {
        if (!extensionsByLanguage.TryGetValue(language, out string[]? values))
        {
            throw new ArgumentException(
                $"שפה לא נתמכת: {language}. אפשר לבחור: {supportedLanguages}, all.");
        }

        extensions.UnionWith(values);
    }

    return extensions;
}

IEnumerable<string> EnumerateSourceFiles(string directory)
{
    var options = new EnumerationOptions
    {
        RecurseSubdirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    foreach (string file in Directory.EnumerateFiles(directory, "*", options))
    {
        yield return file;
    }

    foreach (string child in Directory.EnumerateDirectories(directory, "*", options))
    {
        if (excludedDirectories.Contains(Path.GetFileName(child)))
        {
            continue;
        }

        foreach (string file in EnumerateSourceFiles(child))
        {
            yield return file;
        }
    }
}

static string ValidateSort(string sort)
{
    sort = sort.Trim().ToLowerInvariant();

    if (sort is not ("name" or "type"))
    {
        throw new ArgumentException("ערך המיון חייב להיות name או type.");
    }

    return sort;
}

static void ValidateAuthor(string? author)
{
    if (author is not null && (author.Contains('\r') || author.Contains('\n')))
    {
        throw new ArgumentException("שם המחבר צריך להיות בשורה אחת.");
    }
}

static string GetOutputPath(string value)
{
    if (string.IsNullOrWhiteSpace(value))
    {
        throw new ArgumentException("יש לספק שם קובץ.");
    }

    string path = Path.GetFullPath(value);

    if (Path.EndsInDirectorySeparator(path) || Directory.Exists(path))
    {
        throw new ArgumentException($"הנתיב צריך לכלול שם קובץ: {path}");
    }

    string? directory = Path.GetDirectoryName(path);

    if (directory is null || !Directory.Exists(directory))
    {
        throw new DirectoryNotFoundException($"תיקיית היעד אינה קיימת: {directory}");
    }

    return path;
}

static string Ask(string prompt, string defaultValue = "")
{
    string hint = defaultValue.Length == 0 ? "" : $" [{defaultValue}]";
    Console.Write($"{prompt}{hint}: ");

    string input = Console.ReadLine()
        ?? throw new InvalidOperationException("הקלט הסתיים לפני מילוי כל התשובות.");

    return string.IsNullOrWhiteSpace(input) ? defaultValue : input.Trim();
}

static bool AskYesNo(string prompt)
{
    return Ask($"{prompt}? כן/לא", "לא").ToLowerInvariant() switch
    {
        "כן" or "y" or "yes" => true,
        "לא" or "n" or "no" => false,
        _ => throw new ArgumentException("יש לענות כן או לא.")
    };
}

static string QuoteResponseValue(string value)
{
    if (value.Contains('"') || value.Contains('#') || value.StartsWith('@'))
    {
        throw new ArgumentException(
            "בקובץ תגובה אין להזין ערך שמכיל מרכאות או #, או שמתחיל ב-@.");
    }

    return $"\"{value}\"";
}

static int Execute(Action action)
{
    try
    {
        action();
        return 0;
    }
    catch (Exception ex) when (
        ex is IOException or UnauthorizedAccessException or
        ArgumentException or NotSupportedException or InvalidOperationException)
    {
        Console.Error.WriteLine($"שגיאה: {ex.Message}");
        return 1;
    }
}
