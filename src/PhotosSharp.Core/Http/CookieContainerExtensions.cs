using System;
using System.Collections;
using System.Net;
using System.Reflection;
using System.Linq;

namespace PhotosSharp.Core.Http;

public static class CookieContainerExtensions
{
    /// <summary>
    /// Retrieves all cookies from a cookie container by reflecting the underlying store.
    /// </summary>
    public static CookieCollection GetAllCookies(this CookieContainer container)
    {
        var cookies = new CookieCollection();
        var table = (Hashtable?)typeof(CookieContainer)
            .GetRuntimeFields()
            .FirstOrDefault(f => f.Name.Contains("domainTable", StringComparison.OrdinalIgnoreCase))?
            .GetValue(container);

        if (table == null)
        {
            return cookies;
        }

        foreach (var key in table.Keys)
        {
            if (key is not string domain) continue;
            if (table[key] is not IEnumerable pathList) continue;

            foreach (var pathListEntry in pathList)
            {
                var type = pathListEntry?.GetType();
                var valuesProperty = type?.GetRuntimeProperty("Values");
                if (valuesProperty?.GetValue(pathListEntry) is not CookieCollection col)
                {
                    continue;
                }

                cookies.Add(col);
            }
        }

        return cookies;
    }
}
