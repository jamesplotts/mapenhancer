using Railroader.Modding;

namespace MapEnhancer.Native;

public sealed class NativeEntryPoint : IModEntryPoint
{
	public void OnModLoad(IModContext context)
	{
		Loader.LoadNative(context);
	}

	public void OnModUnload()
	{
		Loader.UnloadNative();
	}
}
