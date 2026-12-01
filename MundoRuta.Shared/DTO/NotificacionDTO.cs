using System;

namespace MundoRuta.Shared.DTO
{
    // Espejo de la entidad Notificacion (sin propiedades de navegación) que devuelve GET api/notificaciones/usuario/{id}
    // en la rama origin/feature/historial-notificaciones.
    public class NotificacionDTO
    {
        public int Id { get; set; }
        public int? UsuarioId { get; set; }
        public int? PrestadorId { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string Mensaje { get; set; } = string.Empty;
        public string? Tipo { get; set; }
        public string? UrlAccion { get; set; }
        public bool Leida { get; set; }
        public DateTime FechaCreacion { get; set; }
    }
}