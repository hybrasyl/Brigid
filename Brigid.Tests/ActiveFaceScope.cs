using Brigid.Rendering;

namespace Brigid.Tests;

//the engine is a static singleton; leaving another face active leaks into every test sharing the FontEngine collection
internal sealed class ActiveFaceScope : IDisposable
{
    private readonly int Original = FontEngine.Instance.ActiveFontIndex;

    public void Dispose() => FontEngine.Instance.SetActiveFont(Original);
}
