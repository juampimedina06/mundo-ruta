using System;

namespace MundoRuta.Shared.DTO
{
    public class CrearNotificacionDTO
    {
        public int? UsuarioId { get; set; }
        public int? PrestadorId { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string Mensaje { get; set; } = string.Empty;
        public string? Tipo { get; set; }
        public string? UrlAccion { get; set; }
    }
}
