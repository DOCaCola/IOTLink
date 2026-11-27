using System;

namespace IOTLinkAPI.Helpers
{
    public readonly struct SizeFormat
    {
        public string Unit { get; }
        private readonly int _roundDigits;

        public SizeFormat(string format)
        {
            string[] parts = format.Split(':');
            Unit = parts[0] is "KB" or "MB" or "GB" or "TB" ? parts[0] : "B";
            _roundDigits = parts.Length > 1 ? MathHelper.ToInteger(parts[1]) : 0;
        }

        public double Convert(long bytes)
        {
            return Math.Round(UnitsHelper.ConvertSize(bytes, Unit), _roundDigits);
        }
    }
}
