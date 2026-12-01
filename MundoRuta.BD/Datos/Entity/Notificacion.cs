using System;

namespace MundoRuta.BD.Datos.Entity
{
    // Notificación visible en la campanita del cliente. UrlAccion habilita la navegación directa.
    public class Notificacion : EntidadBase
    {
        public int? UsuarioId { get; set; }
        public Usuario? Usuario { get; set; }
        public int? PrestadorId { get; set; }
        public PrestadorServicio? Prestador { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string Mensaje { get; set; } = string.Empty;
        public string? Tipo { get; set; }
        public string? UrlAccion { get; set; }
        public bool Leida { get; set; } = false;
        public DateTime FechaCreacion { get; set; } = DateTime.Now;
    }
}
