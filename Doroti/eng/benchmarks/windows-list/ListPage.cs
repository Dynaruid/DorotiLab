using Doroti.Framework.Painting;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using M = Doroti.Material;

namespace ListBench;

internal sealed class ListPage : StatelessWidget
{
    private static readonly Uint8List Thumbnail = new(File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "thumbnail.jpg")));

    public override Widget build(BuildContext context) => new M.Scaffold(body: new Column(children: [
        new SizedBox(height: 56, child: new M.TextField(decoration: new M.InputDecoration(labelText: "Search"))),
        new Expanded(child: ListView.CreateBuilder(itemCount: 100, itemExtent: 64, itemBuilder: (_, i) =>
            new Row(children: [
                Image.CreateMemory(Thumbnail, width: 64, height: 64, fit: BoxFit.cover),
                new SizedBox(width: 12), new Text($"Album {i + 1}")
            ])))
    ]));
}
