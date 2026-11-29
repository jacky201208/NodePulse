using System;

namespace NodePulse.Services
{
    public sealed class JavaVersionRange
    {
        public static readonly JavaVersionRange All = new(null, true, null, true);

        public Version? Lower { get; }
        public bool LowerInclusive { get; }
        public Version? Upper { get; }
        public bool UpperInclusive { get; }

        public bool HasLower => Lower != null;
        public bool HasUpper => Upper != null;

        private JavaVersionRange(Version? lower, bool lowerInclusive, Version? upper, bool upperInclusive)
        {
            Lower = lower;
            LowerInclusive = lowerInclusive;
            Upper = upper;
            UpperInclusive = upperInclusive;
        }

        public static JavaVersionRange AtLeast(Version lower) => new(lower, true, null, true);

        public static JavaVersionRange AtMost(Version upper) => new(null, true, upper, true);

        public static JavaVersionRange LessThan(Version upper) => new(null, true, upper, false);

        public static JavaVersionRange Between(Version lower, Version upper) => new(lower, true, upper, false);

        public static JavaVersionRange Exactly(int major) =>
            new(new Version(major, 0), true, new Version(major + 1, 0), false);

        public bool Contains(Version version)
        {
            if (Lower != null)
            {
                var cmp = version.CompareTo(Lower);
                if (cmp < 0) return false;
                if (cmp == 0 && !LowerInclusive) return false;
            }

            if (Upper != null)
            {
                var cmp = version.CompareTo(Upper);
                if (cmp > 0) return false;
                if (cmp == 0 && !UpperInclusive) return false;
            }

            return true;
        }

        public bool ContainsMajor(int major) => Contains(new Version(major, 0));

        public bool IsEmpty
        {
            get
            {
                if (Lower == null || Upper == null) return false;
                var cmp = Lower.CompareTo(Upper);
                if (cmp > 0) return true;
                if (cmp == 0) return !(LowerInclusive && UpperInclusive);
                return false;
            }
        }

        public JavaVersionRange Intersect(JavaVersionRange other)
        {
            Version? lower = Lower;
            bool lowerInclusive = LowerInclusive;

            if (other.Lower != null)
            {
                if (lower == null)
                {
                    lower = other.Lower;
                    lowerInclusive = other.LowerInclusive;
                }
                else
                {
                    var cmp = lower.CompareTo(other.Lower);
                    if (cmp < 0)
                    {
                        lower = other.Lower;
                        lowerInclusive = other.LowerInclusive;
                    }
                    else if (cmp == 0)
                    {
                        lowerInclusive = lowerInclusive && other.LowerInclusive;
                    }
                }
            }

            Version? upper = Upper;
            bool upperInclusive = UpperInclusive;

            if (other.Upper != null)
            {
                if (upper == null)
                {
                    upper = other.Upper;
                    upperInclusive = other.UpperInclusive;
                }
                else
                {
                    var cmp = upper.CompareTo(other.Upper);
                    if (cmp > 0)
                    {
                        upper = other.Upper;
                        upperInclusive = other.UpperInclusive;
                    }
                    else if (cmp == 0)
                    {
                        upperInclusive = upperInclusive && other.UpperInclusive;
                    }
                }
            }

            return new JavaVersionRange(lower, lowerInclusive, upper, upperInclusive);
        }

        public int MinMajor => Lower?.Major ?? 8;

        public int MaxMajor
        {
            get
            {
                if (Upper == null) return 0;
                return UpperInclusive ? Upper.Major : Upper.Major - 1;
            }
        }

        public string Describe()
        {
            if (Lower == null && Upper == null) return "任意版本";

            if (Lower != null && Upper != null)
            {
                if (LowerInclusive && !UpperInclusive)
                {
                    var upperMajor = Upper.Major - 1;
                    if (Upper.Minor <= 0 && Upper.Build <= 0)
                    {
                        if (Lower.Major == upperMajor)
                            return $"Java {Lower.Major}";
                        return $"Java {Lower.Major} ~ {upperMajor}";
                    }
                }

                return $"Java {Lower} ~ {Upper}";
            }

            if (Lower != null)
                return $"Java {Lower.Major} 或更高版本";

            if (UpperInclusive)
                return $"Java {Upper!.Major} 或更低版本";

            return $"低于 Java {Upper!.Major} 的版本";
        }

        public override string ToString() => Describe();
    }
}