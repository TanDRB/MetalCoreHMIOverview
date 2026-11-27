namespace MetalCoreHMIOverview.Models
{
    public static class GridLayout
    {
        public static int Columns(int count) => count switch
        {
            <= 3 => Math.Max(1, count),
            <= 10 => DivideUp(count, 2),
            <= 15 => DivideUp(count, 3),
            _ => (int)Math.Ceiling(Math.Sqrt(count))
        };

        public static int Rows(int count) => Math.Max(1, DivideUp(count, Columns(count)));

        private static int DivideUp(int value, int divisor) => (value + divisor - 1) / divisor;
    }
}
