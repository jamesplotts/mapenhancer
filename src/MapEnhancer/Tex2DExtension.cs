using UnityEngine;

namespace MapEnhancer;

public static class Tex2DExtension
{
	public static Texture2D Circle(this Texture2D tex, int x, int y, int r, Color color)
	{
		float num = r * r;
		for (int i = 0; i < tex.width; i++)
		{
			for (int j = 0; j < tex.height; j++)
			{
				if ((float)((x - i) * (x - i) + (y - j) * (y - j)) < num)
				{
					tex.SetPixel(i, j, color);
				}
			}
		}
		return tex;
	}
}
