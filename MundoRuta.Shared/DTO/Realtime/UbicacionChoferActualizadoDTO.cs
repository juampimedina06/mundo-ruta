using System;

namespace MundoRuta.Shared.DTO.Realtime
{
    public class UbicacionChoferActualizadoDTO
    {
        public int IdViaje { get; set; }

        public int? IdChofer { get; set; }

        public double Latitud { get; set; }

        public double Longitud { get; set; }

        public double? Rumbo { get; set; }

        public double? VelocidadKmh { get; set; }

        public double? PrecisionMetros { get; set; }

        public DateTime FechaHora { get; set; } = DateTime.Now;
    }
}
