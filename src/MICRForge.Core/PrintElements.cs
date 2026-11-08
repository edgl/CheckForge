using System;

namespace MICRForge.Core
{
    public abstract class PrintElement
    {
        protected PrintElement(int x, int y)
        {
            X = x;
            Y = y;
        }

        public int X { get; private set; }
        public int Y { get; private set; }
    }

    public sealed class TextElement : PrintElement
    {
        public TextElement(int x, int y, string text, decimal sizePoints = 10m, string font = "Arial")
            : base(x, y)
        {
            Text = text ?? throw new ArgumentNullException(nameof(text));
            SizePoints = sizePoints;
            Font = font ?? throw new ArgumentNullException(nameof(font));
        }

        public string Text { get; private set; }
        public decimal SizePoints { get; private set; }
        public string Font { get; private set; }
    }

    public sealed class ImageElement : PrintElement
    {
        public ImageElement(int x, int y, string assetName, int widthMils, int heightMils)
            : base(x, y)
        {
            AssetName = assetName ?? throw new ArgumentNullException(nameof(assetName));
            WidthMils = widthMils;
            HeightMils = heightMils;
        }

        public string AssetName { get; private set; }
        public int WidthMils { get; private set; }
        public int HeightMils { get; private set; }
    }

    public sealed class MicrElement : PrintElement
    {
        public MicrElement(int x, int y, string value)
            : base(x, y)
        {
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public string Value { get; private set; }
    }
}
