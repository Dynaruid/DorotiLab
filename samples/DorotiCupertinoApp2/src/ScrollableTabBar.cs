using Doroti.Cupertino;
using Doroti.Framework.Animation;
using Doroti.Framework.Foundation;
using Doroti.Framework.Gestures;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Scheduler;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using TextStyle = Doroti.Framework.Painting.TextStyle;

namespace DorotiCupertinoApp2;

/// <summary>
/// A <see cref="CupertinoTabBar"/> whose tabs keep their own width, with a small gap between them.
/// The tabs are centered while they fit and scroll sideways when they do not.
/// </summary>
internal sealed class ScrollableTabBar : CupertinoTabBar
{
    public ScrollableTabBar(
        List<BottomNavigationBarItem> items,
        Key? key = null,
        Action<long>? onTap = null,
        long currentIndex = 0,
        Color? backgroundColor = null,
        Color? activeColor = null,
        Color? inactiveColor = null,
        double iconSize = 30.0,
        double? height = null,
        Border? border = null)
        : base(key: key, items: items, onTap: onTap, currentIndex: currentIndex,
            backgroundColor: backgroundColor, activeColor: activeColor, inactiveColor: inactiveColor!,
            iconSize: iconSize, height: height, border: border)
    {
    }

    public override Widget build(BuildContext context)
    {
        var theme = CupertinoTheme.of(context);
        var bottomPadding = MediaQuery.viewPaddingOf(context).bottom;
        BorderSide Resolve(BorderSide side) => Equals(side, BorderSide.none)
            ? side
            : side.copyWith(color: CupertinoDynamicColor.resolve(side.color, context));

        Widget bar = new DecoratedBox(
            decoration: new BoxDecoration(
                color: CupertinoDynamicColor.resolve(backgroundColor ?? theme.barBackgroundColor, context),
                border: border is null ? null : new Border(
                    top: Resolve(border.top), left: Resolve(border.left),
                    bottom: Resolve(border.bottom), right: Resolve(border.right))),
            child: new SizedBox(
                height: height + bottomPadding,
                child: new Padding(
                    padding: EdgeInsets.CreateOnly(bottom: bottomPadding),
                    child: new ScrollableTabRow(
                        items, currentIndex, onTap, iconSize,
                        theme.textTheme.tabLabelTextStyle,
                        CupertinoDynamicColor.resolve(activeColor ?? theme.primaryColor, context),
                        CupertinoDynamicColor.resolve(inactiveColor, context)))));

        return opaque(context)
            ? bar
            : new ClipRect(child: new BackdropFilter(filter: new ImageFilter(sigmaX: 10, sigmaY: 10), child: bar));
    }

    // CupertinoTabScaffold copies the bar on every build, so the copy must keep this type.
    public override CupertinoTabBar copyWith(
        Key? key = null,
        List<BottomNavigationBarItem>? items = null,
        Color? backgroundColor = null,
        Color? activeColor = null,
        Color? inactiveColor = null,
        double? iconSize = null,
        double? height = null,
        Border? border = null,
        long? currentIndex = null,
        Action<long>? onTap = null) =>
        new ScrollableTabBar(
            key: key ?? this.key,
            items: items ?? this.items,
            backgroundColor: backgroundColor ?? this.backgroundColor,
            activeColor: activeColor ?? this.activeColor,
            inactiveColor: inactiveColor ?? this.inactiveColor,
            iconSize: iconSize ?? this.iconSize,
            height: height ?? this.height,
            border: border ?? this.border,
            currentIndex: currentIndex ?? this.currentIndex,
            onTap: onTap ?? this.onTap);
}

internal sealed class ScrollableTabRow(
    List<BottomNavigationBarItem> items,
    long currentIndex,
    Action<long>? onTap,
    double iconSize,
    TextStyle labelStyle,
    Color activeColor,
    Color inactiveColor) : StatefulWidget
{
    public List<BottomNavigationBarItem> Items { get; } = items;
    public long CurrentIndex { get; } = currentIndex;
    public Action<long>? OnTap { get; } = onTap;
    public double IconSize { get; } = iconSize;
    public TextStyle LabelStyle { get; } = labelStyle;
    public Color ActiveColor { get; } = activeColor;
    public Color InactiveColor { get; } = inactiveColor;

    public override IState createState() => new ScrollableTabRowState();
}

internal sealed class ScrollableTabRowState : State<ScrollableTabRow>
{
    private const double TabGap = 8;
    private const double EdgePadding = 12;
    private const double MinTabWidth = 56;

    private readonly ScrollController _scrollController = new();
    private readonly List<GlobalKey<IState>> _tabKeys = new();
    private double _viewportWidth;

    public override void dispose()
    {
        _scrollController.dispose();
        base.dispose();
    }

    public override void didUpdateWidget(ScrollableTabRow oldWidget)
    {
        base.didUpdateWidget(oldWidget);
        if (widget.CurrentIndex != oldWidget.CurrentIndex)
            RevealCurrentTab(new Duration(250_000));
    }

    private void RevealCurrentTab(Duration duration) =>
        SchedulerBinding.instance.addPostFrameCallback(timestamp =>
        {
            if (mounted && _tabKeys[(int)widget.CurrentIndex].currentContext is { } tabContext)
                _ = Scrollable.ensureVisible(tabContext, alignment: 0.5, duration: duration, curve: Curves.easeOut);
        });

    public override Widget build(BuildContext context)
    {
        while (_tabKeys.Count < widget.Items.Count)
            _tabKeys.Add(new GlobalKey<IState>());

        var tabs = new List<Widget>();
        for (var index = 0; index < widget.Items.Count; index++)
            tabs.Add(BuildTab(context, index));

        return new TextFieldTapRegion(child: new ScrollConfiguration(
            // Desktop pointers can drag the row too; a scrollbar would cover the labels.
            behavior: ScrollConfiguration.of(context).copyWith(
                scrollbars: false,
                dragDevices: [PointerDeviceKind.touch, PointerDeviceKind.mouse, PointerDeviceKind.stylus, PointerDeviceKind.trackpad]),
            child: new LayoutBuilder(builder: (_, constraints) =>
            {
                if (_viewportWidth != constraints.maxWidth)
                {
                    // Resizing or rotating must not leave the selected tab outside the view.
                    _viewportWidth = constraints.maxWidth;
                    RevealCurrentTab(Duration.zero);
                }
                return new SingleChildScrollView(
                    controller: _scrollController,
                    scrollDirection: Axis.horizontal,
                    padding: EdgeInsets.CreateSymmetric(horizontal: EdgePadding),
                    child: new ConstrainedBox(
                        constraints: new BoxConstraints(minWidth: Math.Max(0, constraints.maxWidth - EdgePadding * 2)),
                        child: new Semantics(
                            explicitChildNodes: true,
                            child: new Row(
                                mainAxisAlignment: MainAxisAlignment.center,
                                crossAxisAlignment: CrossAxisAlignment.stretch,
                                spacing: TabGap,
                                children: tabs))));
            })));
    }

    private Widget BuildTab(BuildContext context, int index)
    {
        var item = widget.Items[index];
        var active = index == widget.CurrentIndex;
        var color = active ? widget.ActiveColor : widget.InactiveColor;
        var content = new List<Widget> { new Expanded(child: new Center(child: active ? item.activeIcon : item.icon)) };
        if (item.label is { } label)
            content.Add(new Text(label, semanticsLabel: item.semanticsLabel));

        return new Semantics(
            key: _tabKeys[index],
            selected: active,
            hint: CupertinoLocalizations.of(context).tabSemanticsLabel(tabIndex: index + 1, tabCount: widget.Items.Count),
            child: new MouseRegion(
                cursor: SystemMouseCursors.click,
                child: new GestureDetector(
                    behavior: HitTestBehavior.opaque,
                    onTap: widget.OnTap is { } onTap ? () => onTap(index) : null,
                    child: new ConstrainedBox(
                        constraints: new BoxConstraints(minWidth: MinTabWidth),
                        child: new Padding(
                            padding: EdgeInsets.CreateOnly(bottom: 4),
                            child: IconTheme.merge(
                                data: new IconThemeData(color: color, size: widget.IconSize),
                                child: new DefaultTextStyle(
                                    style: widget.LabelStyle.copyWith(color: color),
                                    child: new Column(children: content))))))));
    }
}
