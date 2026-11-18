using System;

namespace MapEnhancer.Native;

internal static class NativeCleanup
{
	internal static void Run(Action action, Action<Exception> reportFailure)
	{
		try
		{
			action();
		}
		catch (Exception obj)
		{
			try
			{
				reportFailure(obj);
			}
			catch
			{
			}
		}
	}
}
