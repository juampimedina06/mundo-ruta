using System;
using MundoRuta.Shared;

namespace MundoRuta.Server.Client.Infraestructura
{
    public static class ResolutorRutaNotificacion
    {
        public static string? Resolver(string? url, string? rol)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return null;
            }

            string destino = url.Trim();
            if (!destino.StartsWith('/'))
            {
                destino = "/" + destino;
            }

            if (string.IsNullOrWhiteSpace(rol))
            {
                return destino;
            }

            string lower = destino.ToLowerInvariant();

            if (string.Equals(rol, Roles.Prestador, StringComparison.OrdinalIgnoreCase))
            {
                if (lower.StartsWith("/viajes/") || lower == "/viajes" || lower == "/mis-viajes")
                {
                    return "/prestador/viajes";
                }

                if (lower.StartsWith("/chofer/") || lower.StartsWith("/admin/") || lower.StartsWith("/usuario/"))
                {
                    return "/prestador/viajes";
                }

                return destino;
            }

            if (string.Equals(rol, Roles.Chofer, StringComparison.OrdinalIgnoreCase))
            {
                if (lower.StartsWith("/viajes/"))
                {
                    int idViaje = ExtraerIdViaje(destino, "/viajes/");
                    return idViaje > 0 ? $"/chofer/viaje-activo/{idViaje}" : "/chofer/home";
                }

                if (lower.StartsWith("/prestador/") || lower.StartsWith("/admin/") || lower.StartsWith("/usuario/"))
                {
                    return "/chofer/home";
                }

                return destino;
            }

            if (string.Equals(rol, Roles.Admin, StringComparison.OrdinalIgnoreCase))
            {
                if (lower.StartsWith("/viajes/"))
                {
                    return "/admin/comisiones";
                }

                if (lower.StartsWith("/prestador/") || lower.StartsWith("/chofer/") || lower.StartsWith("/usuario/"))
                {
                    return "/admin/dashboard";
                }

                return destino;
            }

            if (string.Equals(rol, Roles.Usuario, StringComparison.OrdinalIgnoreCase))
            {
                if (lower.StartsWith("/chofer/viaje-activo/"))
                {
                    int idViaje = ExtraerIdViaje(destino, "/chofer/viaje-activo/");
                    return idViaje > 0 ? $"/viajes/{idViaje}" : "/mis-viajes";
                }

                if (lower.StartsWith("/prestador/") || lower.StartsWith("/chofer/") || lower.StartsWith("/admin/"))
                {
                    return "/mis-viajes";
                }

                return destino;
            }

            return destino;
        }

        private static int ExtraerIdViaje(string ruta, string prefijo)
        {
            string resto = ruta.Substring(prefijo.Length);
            int barra = resto.IndexOf('/');
            string segmento = barra >= 0 ? resto.Substring(0, barra) : resto;
            int query = segmento.IndexOf('?');
            if (query >= 0)
            {
                segmento = segmento.Substring(0, query);
            }

            return int.TryParse(segmento, out int id) && id > 0 ? id : 0;
        }
    }
}
