using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace UmaTrainingPlanner.Views;

/// <summary>
/// 同じ大きさの要素を折り返して並べるパネル。見えている要素だけを作る。
/// 数百枚の画像を並べても、並べ替えや絞り込みで画面が止まらない。
/// </summary>
public sealed class VirtualizingWrapPanel : VirtualizingPanel, IScrollInfo
{
    public static readonly DependencyProperty ItemWidthProperty = DependencyProperty.Register(
        nameof(ItemWidth), typeof(double), typeof(VirtualizingWrapPanel),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
        nameof(ItemHeight), typeof(double), typeof(VirtualizingWrapPanel),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private Size _extent;
    private Size _viewport;
    private double _offset;

    public double ItemWidth
    {
        get => (double)GetValue(ItemWidthProperty);
        set => SetValue(ItemWidthProperty, value);
    }

    public double ItemHeight
    {
        get => (double)GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    public bool CanHorizontallyScroll { get; set; }

    public bool CanVerticallyScroll { get; set; }

    public double ExtentWidth => _extent.Width;

    public double ExtentHeight => _extent.Height;

    public double ViewportWidth => _viewport.Width;

    public double ViewportHeight => _viewport.Height;

    public double HorizontalOffset => 0;

    public double VerticalOffset => _offset;

    public ScrollViewer? ScrollOwner { get; set; }

    private int Columns => Math.Max(1, (int)(_viewport.Width / ItemWidth));

    public void LineUp() => SetVerticalOffset(_offset - ItemHeight / 3);

    public void LineDown() => SetVerticalOffset(_offset + ItemHeight / 3);

    public void PageUp() => SetVerticalOffset(_offset - _viewport.Height);

    public void PageDown() => SetVerticalOffset(_offset + _viewport.Height);

    public void MouseWheelUp() => SetVerticalOffset(_offset - ItemHeight);

    public void MouseWheelDown() => SetVerticalOffset(_offset + ItemHeight);

    public void LineLeft()
    {
    }

    public void LineRight()
    {
    }

    public void PageLeft()
    {
    }

    public void PageRight()
    {
    }

    public void MouseWheelLeft()
    {
    }

    public void MouseWheelRight()
    {
    }

    public void SetHorizontalOffset(double offset)
    {
    }

    public void SetVerticalOffset(double offset)
    {
        var limited = Limit(offset);
        if (limited != _offset)
        {
            _offset = limited;
            ScrollOwner?.InvalidateScrollInfo();
            InvalidateMeasure();
        }
    }

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        var index = GetItemIndex(visual);
        if (index < 0)
        {
            return rectangle;
        }

        var top = index / Columns * ItemHeight;
        if (top < _offset)
        {
            SetVerticalOffset(top);
        }
        else if (top + ItemHeight > _offset + _viewport.Height)
        {
            SetVerticalOffset(top + ItemHeight - _viewport.Height);
        }

        return rectangle;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // 先に子を取り出さないと、生成器が準備されない。
        var children = InternalChildren;
        var generator = ItemContainerGenerator;
        var count = ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;

        _viewport = new(
            double.IsInfinity(availableSize.Width) ? ItemWidth : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? ItemHeight : availableSize.Height);
        var columns = Columns;
        _extent = new(_viewport.Width, (count + columns - 1) / columns * ItemHeight);
        _offset = Limit(_offset);
        ScrollOwner?.InvalidateScrollInfo();

        var first = (int)(_offset / ItemHeight) * columns;
        var last = Math.Min(count - 1, ((int)((_offset + _viewport.Height) / ItemHeight) + 1) * columns - 1);
        RemoveOutside(first, last);
        if (first <= last)
        {
            var start = generator.GeneratorPositionFromIndex(first);
            var childIndex = start.Offset == 0 ? start.Index : start.Index + 1;
            using (generator.StartAt(start, GeneratorDirection.Forward, true))
            {
                for (var i = first; i <= last; i++, childIndex++)
                {
                    if (generator.GenerateNext(out var isNew) is not UIElement child)
                    {
                        break;
                    }

                    if (isNew)
                    {
                        if (childIndex >= children.Count)
                        {
                            AddInternalChild(child);
                        }
                        else
                        {
                            InsertInternalChild(childIndex, child);
                        }

                        generator.PrepareItemContainer(child);
                    }

                    child.Measure(new(ItemWidth, ItemHeight));
                }
            }
        }

        return _viewport;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var columns = Columns;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var index = ItemContainerGenerator.IndexFromGeneratorPosition(new(i, 0));
            InternalChildren[i].Arrange(new(
                index % columns * ItemWidth, index / columns * ItemHeight - _offset, ItemWidth, ItemHeight));
        }

        return finalSize;
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        switch (args.Action)
        {
            case NotifyCollectionChangedAction.Remove:
            case NotifyCollectionChangedAction.Replace:
            case NotifyCollectionChangedAction.Move:
                if (args.ItemUICount > 0)
                {
                    RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
                }

                break;
            case NotifyCollectionChangedAction.Reset:
                // 一覧が入れ替わったら、先頭から見せる。
                _offset = 0;
                break;
        }
    }

    private void RemoveOutside(int first, int last)
    {
        for (var i = InternalChildren.Count - 1; i >= 0; i--)
        {
            var position = new GeneratorPosition(i, 0);
            var index = ItemContainerGenerator.IndexFromGeneratorPosition(position);
            if (index < first || index > last)
            {
                ItemContainerGenerator.Remove(position, 1);
                RemoveInternalChildRange(i, 1);
            }
        }
    }

    private int GetItemIndex(Visual visual)
    {
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            if (InternalChildren[i] == visual || InternalChildren[i].IsAncestorOf(visual))
            {
                return ItemContainerGenerator.IndexFromGeneratorPosition(new(i, 0));
            }
        }

        return -1;
    }

    private double Limit(double offset) => Math.Clamp(offset, 0, Math.Max(0, _extent.Height - _viewport.Height));
}
