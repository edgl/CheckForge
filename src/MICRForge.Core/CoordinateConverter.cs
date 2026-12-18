using System;

namespace MICRForge.Core
{
    public static class CoordinateConverter
    {
        public static int TwipsToDots(int twips, int dpi)
        {
            if (dpi <= 0)
                throw new ArgumentOutOfRangeException(nameof(dpi));
            var dots = decimal.Round((decimal)twips * dpi / 1440m, 0, MidpointRounding.AwayFromZero);
            if (dots < int.MinValue || dots > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(twips));
            return decimal.ToInt32(dots);
        }

        public static int TwipsToPclUnits(int twips)
        {
            return CoordinateConverter.TwipsToDots(twips, 300);
        }
    }
}
