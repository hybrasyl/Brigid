using System.Text;
using Brigid.UiPrimitivesReport;

//usage: dotnet run --project Tools/Brigid.UiPrimitivesReport [-- <repo root>]
var root = args.FirstOrDefault() ?? FindRoot();

if ((root is null) || !Directory.Exists(Path.Combine(root, "Brigid", "Controls")))
{
    Console.Error.WriteLine("No Brigid source found. Run the tool in the repo, or give the repo root as the argument.");

    return 2;
}

var children = ControlScan.OfClient(root);

var folder = Path.Combine(root, "Scripts", "output");
Directory.CreateDirectory(folder);
var path = Path.Combine(folder, "ui-primitives.md");
File.WriteAllText(path, ReportText.Of(children), new UTF8Encoding(false));

foreach (var problem in children.Where(child => child.Problem is not null))
    Console.WriteLine(problem.Describe());

Console.WriteLine($"{children.Count} controls, {children.Count(child => child.Problem is not null)} to fix. {path}");

return children.Any(child => child.Problem is not null) ? 1 : 0;

static string? FindRoot()
{
    for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder is not null; folder = folder.Parent)
        if (File.Exists(Path.Combine(folder.FullName, "Brigid.slnx")))
            return folder.FullName;

    return null;
}
