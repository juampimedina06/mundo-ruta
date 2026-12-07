using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MundoRuta.BD.Datos;
using MundoRuta.BD.Datos.Entity;
using MundoRuta.Server.Hubs;
using MundoRuta.Shared;
using MundoRuta.Shared.DTO;

namespace MundoRuta.Server.Controllers
{
    [ApiController]
    [Route("api/notificaciones")]
    public class NotificacionController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IHubContext<ViajeHub> _hubContext;

        public NotificacionController(AppDbContext context, IHubContext<ViajeHub> hubContext)
        {
            _context = context;
            _hubContext = hubContext;
        }

        [HttpPost]
        public async Task<ActionResult> CrearNotificacion([FromBody] CrearNotificacionDTO dto)
        {
            int? usuarioId = dto.UsuarioId;
            if (!usuarioId.HasValue && dto.PrestadorId.HasValue)
            {
                usuarioId = await _context.PrestadorServicios
                    .AsNoTracking()
                    .Where(p => p.Id == dto.PrestadorId.Value)
                    .Select(p => (int?)p.IdUsuario)
                    .FirstOrDefaultAsync();
            }

            Notificacion notificacion = new Notificacion
            {
                UsuarioId = usuarioId,
                PrestadorId = dto.PrestadorId,
                Titulo = dto.Titulo,
                Mensaje = dto.Mensaje,
                Tipo = dto.Tipo,
                UrlAccion = dto.UrlAccion,
                Leida = false,
                FechaCreacion = DateTime.Now
            };

            _context.Notificaciones.Add(notificacion);
            await _context.SaveChangesAsync();

            await EmitirNuevaNotificacionAsync(ADto(notificacion), usuarioId, dto.PrestadorId);

            return Ok(new { mensaje = "Notificación creada con éxito" });
        }

        [HttpPost("viaje/{viajeId}/asignado")]
        public async Task<ActionResult> NotificarViajeAsignado(int viajeId)
        {
            Viaje? viaje = await _context.Viajes.FindAsync(viajeId);
            if (viaje == null)
            {
                return NotFound(new { mensaje = "Viaje no encontrado" });
            }

            Notificacion notificacion = new Notificacion
            {
                UsuarioId = viaje.IdPasajero > 0 ? viaje.IdPasajero : viaje.IdUsuario,
                Titulo = "Viaje asignado",
                Mensaje = "Un prestador ha aceptado tu viaje",
                UrlAccion = "/viajes/" + viajeId,
                Leida = false,
                FechaCreacion = DateTime.Now
            };

            _context.Notificaciones.Add(notificacion);
            await _context.SaveChangesAsync();

            await EmitirNuevaNotificacionAsync(ADto(notificacion), notificacion.UsuarioId, null);

            return Ok(new { mensaje = "Notificación de asignación enviada" });
        }


        [HttpGet("usuario/{id}")]
        public async Task<ActionResult<List<NotificacionDTO>>> GetNotificacionesUsuario(int id)
        {
            if (id <= 0)
            {
                return BadRequest("El ID del usuario no es válido.");
            }

            List<NotificacionDTO> notificaciones = await _context.Notificaciones
                .AsNoTracking()
                .Where(n => n.UsuarioId == id)
                .OrderByDescending(n => n.FechaCreacion)
                .Take(50)
                .Select(n => ADto(n))
                .ToListAsync();

            return Ok(notificaciones);
        }

        [HttpGet("prestador/{id}")]
        public async Task<ActionResult<List<NotificacionDTO>>> GetNotificacionesPrestador(int id)
        {
            List<NotificacionDTO> notificaciones = await _context.Notificaciones
                .AsNoTracking()
                .Where(n => n.PrestadorId == id)
                .OrderByDescending(n => n.FechaCreacion)
                .Select(n => ADto(n))
                .ToListAsync();

            return Ok(notificaciones);
        }

        [HttpGet("usuario/{id}/no-leidas/cantidad")]
        public async Task<ActionResult<int>> ContarNotificacionesNoLeidas(int id)
        {
            if (id <= 0)
            {
                return BadRequest("El ID del usuario no es válido.");
            }

            int cantidad = await _context.Notificaciones
                .CountAsync(n => n.UsuarioId == id && !n.Leida);

            return Ok(cantidad);
        }

        [HttpPut("{id}/leida")]
        [HttpPut("{id}/leer")]
        public async Task<ActionResult> MarcarComoLeida(int id)
        {
            if (id <= 0)
            {
                return BadRequest("El ID de la notificación no es válido.");
            }

            Notificacion? notificacion = await _context.Notificaciones.FindAsync(id);
            if (notificacion == null)
            {
                return NotFound("Notificación no encontrada.");
            }

            notificacion.Leida = true;
            await _context.SaveChangesAsync();

            return Ok(new { mensaje = "Notificación marcada como leída" });
        }

        [HttpPut("usuario/{id}/leidas")]
        [HttpPut("usuario/{id}/leer-todas")]
        public async Task<ActionResult> MarcarTodasComoLeidas(int id)
        {
            if (id <= 0)
            {
                return BadRequest("El ID del usuario no es válido.");
            }

            List<Notificacion> notificaciones = await _context.Notificaciones
                .Where(n => n.UsuarioId == id && !n.Leida)
                .ToListAsync();

            foreach (Notificacion notificacion in notificaciones)
            {
                notificacion.Leida = true;
            }

            await _context.SaveChangesAsync();

            return Ok(new { mensaje = "Notificaciones marcadas como leídas", cantidad = notificaciones.Count });
        }

        private async Task EmitirNuevaNotificacionAsync(NotificacionDTO notificacion, int? usuarioId, int? prestadorId)
        {
            if (!usuarioId.HasValue)
            {
                return;
            }

            string? rol = await _context.Usuarios
                .AsNoTracking()
                .Where(u => u.Id == usuarioId.Value)
                .Select(u => u.Rol)
                .FirstOrDefaultAsync();

            HashSet<string> grupos = new HashSet<string>
            {
                "usuario_" + usuarioId.Value
            };

            if (string.Equals(rol, Roles.Usuario, StringComparison.OrdinalIgnoreCase))
            {
                grupos.Add("pasajero_" + usuarioId.Value);
            }
            else if (string.Equals(rol, Roles.Prestador, StringComparison.OrdinalIgnoreCase))
            {
                grupos.Add("prestador_" + usuarioId.Value);
            }
            else if (string.Equals(rol, Roles.Chofer, StringComparison.OrdinalIgnoreCase))
            {
                grupos.Add("chofer_" + usuarioId.Value);
            }

            if (prestadorId.HasValue)
            {
                grupos.Add("prestador_" + prestadorId.Value);
            }

            foreach (string grupo in grupos)
            {
                await _hubContext.Clients.Group(grupo).SendAsync("NuevaNotificacion", notificacion);
            }
        }

        private static NotificacionDTO ADto(Notificacion n)
        {
            return new NotificacionDTO
            {
                Id = n.Id,
                UsuarioId = n.UsuarioId,
                PrestadorId = n.PrestadorId,
                Titulo = n.Titulo,
                Mensaje = n.Mensaje,
                Tipo = n.Tipo,
                UrlAccion = n.UrlAccion,
                Leida = n.Leida,
                FechaCreacion = n.FechaCreacion
            };
        }
    }
}
