using System.Globalization;
using System.Windows.Forms;

namespace Vault3ToMarkdown;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0 || HasSwitch(args, "--gui"))
            {
                return RunGui();
            }

            if (args.Length == 1 && IsHelpSwitch(args[0]))
            {
                PrintUsage();
                return 0;
            }

            var parsed = ParseCliArguments(args);
            if (parsed.PositionalArguments.Count < 2)
            {
                PrintUsage();
                return 1;
            }

            var inputPath = Path.GetFullPath(parsed.PositionalArguments[0]);
            var outputFolder = Path.GetFullPath(parsed.PositionalArguments[1]);
            var password = parsed.PositionalArguments.Count >= 3
                ? parsed.PositionalArguments[2]
                : null;

            if (!File.Exists(inputPath))
            {
                Console.Error.WriteLine($"Datei nicht gefunden / File not found: {inputPath}");
                return 2;
            }

            var options = new ConverterOptions
            {
                ForceUnencrypted = parsed.Switches.Contains("--force-unencrypted"),
                ClearOutputDirectory = parsed.Switches.Contains("--clear-output"),
                IncludeRootNode = parsed.Switches.Contains("--include-root"),
                IncludeMetadata = !parsed.Switches.Contains("--no-metadata"),
                CopyImages = !parsed.Switches.Contains("--no-images"),
                PrefixSiblingNames = parsed.Switches.Contains("--prefix-siblings"),
                LeafNodesAsFilesInParent = !parsed.Switches.Contains("--leaf-folders"),
                Log = message => Console.WriteLine(message)
            };

            var converter = new Vault3Converter();
            converter.Convert(inputPath, outputFolder, password, options);

            Console.WriteLine("Fertig / Done.");
            return 0;
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine();
            PrintUsage();
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Fehler / Error:");
            Console.Error.WriteLine(ex.ToString());
            return 99;
        }
    }

    private static int RunGui()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
        return 0;
    }

    private static ParsedArguments ParseCliArguments(IEnumerable<string> args)
    {
        var switches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var positional = new List<string>();

        foreach (var arg in args)
        {
            if (IsHelpSwitch(arg))
            {
                throw new ArgumentException("--help wurde zusammen mit anderen Parametern verwendet / used together with other arguments.");
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (!IsKnownSwitch(arg))
                {
                    throw new ArgumentException($"Unbekannte Option / Unknown option: {arg}");
                }

                switches.Add(arg);
                continue;
            }

            positional.Add(arg);
        }

        return new ParsedArguments
        {
            Switches = switches,
            PositionalArguments = positional
        };
    }

    private static bool IsKnownSwitch(string arg)
    {
        return arg is
            "--gui" or
            "--force-unencrypted" or
            "--clear-output" or
            "--include-root" or
            "--prefix-siblings" or
            "--leaf-folders" or
            "--no-metadata" or
            "--no-images";
    }

    private static bool HasSwitch(IEnumerable<string> args, string expected)
    {
        return args.Any(a => string.Equals(a, expected, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsHelpSwitch(string arg)
    {
        return arg is "-h" or "--help" or "/?" or "/h";
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Verwendung (CLI) / Usage (CLI):");
        Console.WriteLine("  Vault3Converter <input.vl3> <output-folder> [password] [optionen/options]");
        Console.WriteLine();
        Console.WriteLine("Optionen / Options:");
        Console.WriteLine("  --gui                GUI starten / Start GUI");
        Console.WriteLine("  --force-unencrypted  Als unverschluesselt behandeln / Treat as unencrypted");
        Console.WriteLine("  --clear-output       Zielordner leeren / Clear output directory");
        Console.WriteLine("  --include-root       Root exportieren / Export root node");
        Console.WriteLine("  --prefix-siblings    000_ Praefix nutzen / Use 000_ sibling prefix");
        Console.WriteLine("  --leaf-folders       Blattknoten als Ordner (alt) / Export leaf nodes as folders (legacy)");
        Console.WriteLine("  --no-metadata        YAML-Frontmatter aus / Disable YAML front matter");
        Console.WriteLine("  --no-images          Bilder aus / Disable image copy/linking");
        Console.WriteLine();
        Console.WriteLine("Beispiele / Examples:");
        Console.WriteLine(@"  Vault3Converter C:\Pfad\vault.vl3 C:\Export\JoplinMarkdown");
        Console.WriteLine(@"  Vault3Converter C:\Path\vault.vl3 C:\Export\JoplinMarkdown SECRET --clear-output");
        Console.WriteLine(@"  Vault3Converter --gui");
    }

    private sealed class ParsedArguments
    {
        public required HashSet<string> Switches { get; init; }
        public required List<string> PositionalArguments { get; init; }
    }
}
