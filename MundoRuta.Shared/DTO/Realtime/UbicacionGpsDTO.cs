using System;
using System.Collections.Generic;
using System.Text;

namespace MundoRuta.Shared.DTO.Realtime
{
    public class UbicacionGpsDTO
    {
        public int IdViaje { get; set; }
        public int IdChofer { get; set; }
        public double Latitud { get; set; }
        public double Longitud { get; set; }
        public double? Rumbo { get; set; }
        public double? VelocidadKmh { get; set; }

    }

    public class UbicacionChoferActualizadoDTO
    {
        public int IdViaje { get; set; }
        public int IdChofer { get; set; }
        public double Latitud { get; set; }
        public double Longitud { get; set; }
        public double? Rumbo { get; set; }
        public double? VelocidadKmh { get; set; }
        public DateTime FechaHora { get; set; } = DateTime.Now;

    }
}
