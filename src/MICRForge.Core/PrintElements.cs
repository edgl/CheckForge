using System;

namespace MICRForge.Core
{
    public abstract class PrintElement
    {
        protected PrintElement(int xTwips, int yTwips)
        {
            XTwips = xTwips;
            YTwips = yTwips;
        }

        public int XTwips { get; private set; }
        public int YTwips { get; private set; }
    }

    public sealed class TextElement : PrintElement
    {
        public TextElement(int xTwips, int yTwips, string text, decimal sizePoints = 10m, string font = "Arial")
            : base(xTwips, yTwips)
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
        public ImageElement(int xTwips, int yTwips, string assetName, int widthTwips, int heightTwips)
            : base(xTwips, yTwips)
        {
            AssetName = assetName ?? throw new ArgumentNullException(nameof(assetName));
            WidthTwips = widthTwips;
            HeightTwips = heightTwips;
        }

        public string AssetName { get; private set; }
        public int WidthTwips { get; private set; }
        public int HeightTwips { get; private set; }
    }

    public sealed class MicrElement : PrintElement
    {
        public MicrElement(int xTwips, int yTwips, string value)
            : base(xTwips, yTwips)
        {
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public string Value { get; private set; }
    }
}
