using System;

namespace MICRForge.Core
{
    public static class CoordinateConverter
    {
        public static int MilsToDots(int mils, int dpi)
        {
            if (dpi <= 0)
                throw new ArgumentOutOfRangeException(nameof(dpi));
            var dots = decimal.Round((decimal)mils * dpi / 1000m, 0, MidpointRounding.AwayFromZero);
            if (dots < int.MinValue || dots > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(mils));
            return decimal.ToInt32(dots);
        }

        public static int MilsToPclUnits(int mils)
        {
            return CoordinateConverter.MilsToDots(mils, 300);
        }
    }
}
