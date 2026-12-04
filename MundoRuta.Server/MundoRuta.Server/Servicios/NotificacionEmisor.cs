using Microsoft.AspNetCore.SignalR;
using MundoRuta.BD.Datos;
using MundoRuta.BD.Datos.Entity;
using MundoRuta.Server.Hubs;
using MundoRuta.Shared.DTO;

namespace MundoRuta.Server.Servicios
{
    public interface INotificacionEmisor
    {
        Task CrearYEmitirAsync(int idUsuarioDestino, string titulo, string mensaje,
                               string tipo, string urlAccion);
    }

    public class NotificacionEmisor : INotificacionEmisor
    {
        private readonly AppDbContext _context;
        private readonly IHubContext<ViajeHub> _hubContext;

        public NotificacionEmisor(AppDbContext context, IHubContext<ViajeHub> hubContext)
        {
            _context = context;
            _hubContext = hubContext;
        }

        public async Task CrearYEmitirAsync(int idUsuarioDestino, string titulo, string mensaje,
                                            string tipo, string urlAccion)
        {
            if (idUsuarioDestino <= 0) return;

            Notificacion notif = new Notificacion
            {
                UsuarioId = idUsuarioDestino,
                Titulo = titulo,
                Mensaje = mensaje,
                Tipo = tipo,
                UrlAccion = urlAccion,
                Leida = false,
                FechaCreacion = DateTime.Now
            };

            _context.Notificaciones.Add(notif);
            await _context.SaveChangesAsync();

            NotificacionDTO dto = new NotificacionDTO
            {
                Id = notif.Id,
                UsuarioId = notif.UsuarioId,
                PrestadorId = notif.PrestadorId,
                Titulo = notif.Titulo,
                Mensaje = notif.Mensaje,
                Tipo = notif.Tipo,
                UrlAccion = notif.UrlAccion,
                Leida = notif.Leida,
                FechaCreacion = notif.FechaCreacion
            };

            await _hubContext.Clients.Group($"usuario_{idUsuarioDestino}")
                .SendAsync("NuevaNotificacion", dto);
        }
    }
}