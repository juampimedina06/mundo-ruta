using System;
using System.Globalization;

namespace MundoRuta.Server.Client.Infraestructura
{
    public sealed class MetricasRutaGps
    {
        public double? DistanciaRestanteKm { get; init; }

        public double? DistanciaTotalKm { get; init; }

        public int? ProgresoPorcentaje { get; init; }

        public bool TienePosicionChofer { get; init; }

        public DateTime? UltimaSenalGps { get; init; }
    }

    public static class CalculadorRutaGps
    {
        private const double RadioTierraKm = 6371.0;
        private const double VelocidadPromedioKmh = 40.0;
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

        public static bool EsCoordenadaValida(double? latitud, double? longitud)
        {
            if (!latitud.HasValue || !longitud.HasValue)
            {
                return false;
            }

            double lat = latitud.Value;
            double lon = longitud.Value;

            if (double.IsNaN(lat) || double.IsInfinity(lat) || double.IsNaN(lon) || double.IsInfinity(lon))
            {
                return false;
            }

            if (Math.Abs(lat) > 90.0 || Math.Abs(lon) > 180.0)
            {
                return false;
            }

            return !(lat == 0.0 && lon == 0.0);
        }

        public static double CalcularDistanciaKm(double lat1, double lon1, double lat2, double lon2)
        {
            double dLat = GradosARadianes(lat2 - lat1);
            double dLon = GradosARadianes(lon2 - lon1);

            double a = Math.Sin(dLat / 2.0) * Math.Sin(dLat / 2.0)
                + Math.Cos(GradosARadianes(lat1)) * Math.Cos(GradosARadianes(lat2))
                * Math.Sin(dLon / 2.0) * Math.Sin(dLon / 2.0);

            double c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(Math.Max(0.0, 1.0 - a)));
            return RadioTierraKm * c;
        }

        public static MetricasRutaGps CalcularMetricas(
            double? latOrigen,
            double? lonOrigen,
            double? latDestino,
            double? lonDestino,
            double? latActual,
            double? lonActual,
            string? estado,
            DateTime? ultimaSenalGps)
        {
            bool tieneChofer = EsCoordenadaValida(latActual, lonActual);
            bool tieneOrigen = EsCoordenadaValida(latOrigen, lonOrigen);
            bool tieneDestino = EsCoordenadaValida(latDestino, lonDestino);

            double? distanciaTotalKm = null;
            if (tieneOrigen && tieneDestino)
            {
                distanciaTotalKm = CalcularDistanciaKm(latOrigen!.Value, lonOrigen!.Value, latDestino!.Value, lonDestino!.Value);
            }

            string estadoNorm = MundoRuta.Shared.EstadosViaje.Normalizar(estado);
            bool yendoAlOrigen = estadoNorm == "asignado";

            double? distanciaRestanteKm = null;
            if (yendoAlOrigen)
            {
                if (tieneChofer && tieneOrigen)
                {
                    distanciaRestanteKm = CalcularDistanciaKm(latActual!.Value, lonActual!.Value, latOrigen!.Value, lonOrigen!.Value);
                }
            }
            else if (tieneChofer && tieneDestino)
            {
                distanciaRestanteKm = CalcularDistanciaKm(latActual!.Value, lonActual!.Value, latDestino!.Value, lonDestino!.Value);
            }

            int? progreso = null;
            if (EstadosViajeUI.Termino(estado))
            {
                progreso = 100;
                if (distanciaRestanteKm.HasValue && distanciaRestanteKm.Value < 0.25)
                {
                    distanciaRestanteKm = 0.0;
                }
            }
            else if (!yendoAlOrigen && distanciaRestanteKm.HasValue && distanciaTotalKm.HasValue)
            {
                if (distanciaTotalKm.Value <= 0.05)
                {
                    progreso = distanciaRestanteKm.Value <= 0.05 ? 100 : 0;
                }
                else
                {
                    double fraccion = 1.0 - (distanciaRestanteKm.Value / distanciaTotalKm.Value);
                    progreso = Math.Clamp((int)Math.Round(fraccion * 100.0, MidpointRounding.AwayFromZero), 0, 100);
                }
            }

            return new MetricasRutaGps
            {
                DistanciaRestanteKm = distanciaRestanteKm,
                DistanciaTotalKm = distanciaTotalKm,
                ProgresoPorcentaje = progreso,
                TienePosicionChofer = tieneChofer,
                UltimaSenalGps = ultimaSenalGps
            };
        }

        public static string FormatearDistancia(double? distanciaKm)
        {
            if (!distanciaKm.HasValue)
            {
                return "Sin datos";
            }

            double valor = Math.Max(0.0, distanciaKm.Value);

            if (valor < 1.0)
            {
                int metros = (int)Math.Round(valor * 1000.0, MidpointRounding.AwayFromZero);
                return metros + " m";
            }

            return valor.ToString("0.0", Cultura) + " km";
        }

        public static string FormatearTiempoEstimado(double? distanciaKm)
        {
            if (!distanciaKm.HasValue)
            {
                return string.Empty;
            }

            double valor = Math.Max(0.0, distanciaKm.Value);
            if (valor <= 0.1)
            {
                return "Arribando";
            }

            int minutosTotales = Math.Max(1, (int)Math.Round((valor / VelocidadPromedioKmh) * 60.0, MidpointRounding.AwayFromZero));
            if (minutosTotales < 60)
            {
                return "~" + minutosTotales + " min";
            }

            int horas = minutosTotales / 60;
            int minutos = minutosTotales % 60;
            return minutos == 0 ? $"~{horas} h" : $"~{horas} h {minutos} min";
        }

        public static string FormatearCoordenadas(double? latitud, double? longitud)
        {
            if (!EsCoordenadaValida(latitud, longitud))
            {
                return "Esperando GPS";
            }

            return string.Create(CultureInfo.InvariantCulture, $"{latitud!.Value:F5}, {longitud!.Value:F5}");
        }

        public static string FormatearUltimaSenal(DateTime? fecha)
        {
            if (!fecha.HasValue)
            {
                return "Sin señal aún";
            }

            DateTime local = fecha.Value.Kind == DateTimeKind.Utc
                ? fecha.Value.ToLocalTime()
                : fecha.Value;

            if (local.Date == DateTime.Today)
            {
                return local.ToString("HH:mm:ss", Cultura);
            }

            return local.ToString("dd/MM/yyyy HH:mm:ss", Cultura);
        }

        private static double GradosARadianes(double grados)
        {
            return grados * Math.PI / 180.0;
        }
    }
}
