using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;

/// <summary>Selecting in the widget inspector reports whether the selection changed.</summary>
internal static class WidgetInspectorSelectionRegression
{
    internal static void Run()
    {
        var focus = new FocusManager();
        var owner = new BuildOwner(focusManager: focus);
        var container = new RenderProxyBox();
        // The selection forgets a render object that is not attached to a pipeline.
        var pipeline = new PipelineOwner { rootNode = container };
        var root = new RenderObjectToWidgetAdapter<RenderBox>(container: container,
            child: new SizedBox(width: 10, child: SizedBox.CreateShrink())).attachToRenderTree(owner);
        var inspector = WidgetInspectorService.instance;
        try
        {
            Element element = null!;
            root.visitChildren(child => element = child);
            Check(inspector.setSelection(element), "selecting an element changes the selection");
            Check(!inspector.setSelection(element), "selecting the same element again changes nothing");
            var renderObject = ((RenderConstrainedBox)container.child!).child!;
            Check(inspector.setSelection(renderObject), "selecting a render object changes the selection");
            Check(!inspector.setSelection(renderObject), "selecting the same render object again changes nothing");
            Check(!inspector.setSelection(null) && !inspector.setSelection("text"),
                "an object that cannot be selected changes nothing");
            Check(!inspector.setSelectionById(null), "an unknown id changes nothing");
        }
        finally
        {
            inspector.selection.clear();
            new RenderObjectToWidgetAdapter<RenderBox>(container: container, child: null).attachToRenderTree(owner, root);
            owner.buildScope(root);
            owner.finalizeTree();
            pipeline.rootNode = null;
            root.deactivate();
            root.unmount();
            focus.rootScope.dispose();
        }
        Console.WriteLine("PASS: the widget inspector reports an unchanged or impossible selection instead of throwing");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
