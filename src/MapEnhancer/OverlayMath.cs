using System;

namespace MapEnhancer;

internal static class OverlayMath
{
	internal static int GradeBand(float percent)
	{
		if (float.IsNaN(percent) || float.IsInfinity(percent))
		{
			return -1;
		}
		percent = Math.Abs(percent);
		if (!(percent < 0.1f))
		{
			if (!(percent < 1f))
			{
				if (!(percent < 2f))
				{
					if (!(percent < 3f))
					{
						return 4;
					}
					return 3;
				}
				return 2;
			}
			return 1;
		}
		return 0;
	}

	internal static int UnitBand(float value)
	{
		if (float.IsNaN(value) || float.IsInfinity(value))
		{
			return -1;
		}
		if (!(value <= 0f))
		{
			if (!(value < 0.25f))
			{
				if (!(value < 0.5f))
				{
					if (!(value < 0.75f))
					{
						return 4;
					}
					return 3;
				}
				return 2;
			}
			return 1;
		}
		return 0;
	}

	internal static int ClassBand(int value)
	{
		if (value < 0 || value > 5)
		{
			return -1;
		}
		return value;
	}
}
