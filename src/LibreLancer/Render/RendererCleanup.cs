using System;
using System.Collections.Generic;

namespace LibreLancer.Render;

internal static class RendererCleanup
{
    public static void DisposeAll(params IDisposable?[] resources)
    {
        List<Exception>? errors = null;
        foreach (var resource in resources)
        {
            try
            {
                resource?.Dispose();
            }
            catch (Exception ex)
            {
                (errors ??= new()).Add(ex);
            }
        }

        if (errors != null)
            throw new AggregateException("One or more renderer resources failed to dispose", errors);
    }
}
