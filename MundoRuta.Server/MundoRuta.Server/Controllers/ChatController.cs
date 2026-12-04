using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MundoRuta.BD.Datos;
using MundoRuta.BD.Datos.Entity;
using MundoRuta.Repositorio;
using MundoRuta.Repositorio.Repositorios;
using MundoRuta.Server.Hubs;
using MundoRuta.Servicios.Notificaciones;
using MundoRuta.Shared;
using MundoRuta.Shared.DTO;
using MundoRuta.Shared.DTO.Realtime;

namespace MundoRuta.Server.Controllers
{
    [Route("api/chat")]
    [ApiController]


    public class ChatController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IMensajeRepositorio _mensajeRepo;
        private readonly IChatRepositorio _chatRepo;
        private readonly IHubContext<ViajeHub> _hubContext;
     

        // Estados en los que el viaje está en curso y el chat queda habilitado.
        private static readonly string[] EstadosActivos = { "asignado", "carga-subida", "en-transito", "llegada-destino" };

        public ChatController(
            AppDbContext context,
            IMensajeRepositorio mensajeRepo,
            IChatRepositorio chatRepo,
            IHubContext<ViajeHub> hubContext)
        {
            _context = context;
            _mensajeRepo = mensajeRepo;
            _chatRepo = chatRepo;
            _hubContext = hubContext;
        }

        // La BD guarda los estados en dos formatos ("ASIGNADO" y "Carga-subida"), por eso se normalizan antes de comparar.
        private static bool EstadoPermiteChat(string? estado)
        {
            if (string.IsNullOrWhiteSpace(estado))
            {
                return false;
            }

            string normalizado = estado.Trim().Replace('_', '-').ToLowerInvariant();
            return EstadosActivos.Contains(normalizado);
        }


        private async Task CrearYEmitirNotificacionAsync(
         int idUsuarioDestino,
         string titulo,
         string mensaje,
         string tipo,
         string urlAccion)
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

            await _hubContext.Clients.Group($"usuario_{idUsuarioDestino}")
                .SendAsync("NuevaNotificacion", new
                {
                    Id = notif.Id,
                    UsuarioId = notif.UsuarioId,
                    Titulo = notif.Titulo,
                    Mensaje = notif.Mensaje,
                    Tipo = notif.Tipo,
                    UrlAccion = notif.UrlAccion,
                    Leida = notif.Leida,
                    FechaCreacion = notif.FechaCreacion
                });
        }



        [HttpPost("viajes/{viajeId}/mensajes")]
        public async Task<ActionResult> EnviarMensaje(int viajeId, CrearMensajeDTO dto)
        {
            var viaje = await _context.Viajes.FindAsync(viajeId);
            if (viaje == null) return NotFound("Viaje no encontrado.");

            var estadosActivos = EstadosViaje.Activos;
            if (!estadosActivos.Contains(viaje.Estado))
            {
                return BadRequest(new { mensaje = "El chat está deshabilitado. El viaje no se encuentra en curso." });
            }

            var chat = await _chatRepo.ObtenerPorViajeId(viajeId);
            if (chat == null)
            {
                var nuevoChat = new Chat { IdViaje = viajeId, Viaje = viaje, FechaInicio = DateTime.Now };
                await _chatRepo.CrearChat(nuevoChat);
                chat = nuevoChat;
            }

            if (dto.IdEmisor == viaje.IdPasajero && viaje.IdChofer == null)
                throw new InvalidOperationException("El viaje todavía no tiene chofer asignado.");

            int idChoferUsuario = 0;
            if (viaje.IdChofer.HasValue && viaje.IdChofer.Value > 0)
            {
                var chofer = await _context.Choferes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == viaje.IdChofer.Value);
                idChoferUsuario = chofer != null && chofer.IdUsuario > 0 ? chofer.IdUsuario : viaje.IdChofer.Value;
            }

            int idReceptor = dto.IdEmisor == viaje.IdPasajero
                             ? (idChoferUsuario > 0 ? idChoferUsuario : viaje.IdUsuario)
                             : viaje.IdPasajero;

            var mensaje = new Mensaje
            {
                IdChat = chat.Id,
                IdEmisor = dto.IdEmisor,
                IdDestinatario = idReceptor,
                Contenido = dto.Contenido,
                EnviadoEn = DateTime.Now
            };

            Mensaje guardado = await _mensajeRepo.CrearMensaje(mensaje);

            // 1. Emitir el mensaje en vivo (después de guardar)
            NuevoMensajeChatDTO evento = new NuevoMensajeChatDTO
            {
                IdMensaje = guardado.Id,
                IdChat = chat.Id,
                IdViaje = viajeId,
                IdEmisor = guardado.IdEmisor ?? 0,
                IdDestinatario = guardado.IdDestinatario,
                Contenido = guardado.Contenido,
                EnviadoEn = guardado.EnviadoEn
            };

            await _hubContext.Clients.Group($"viaje_{viajeId}")
                .SendAsync("NuevoMensajeChat", evento);

            // 2. Persistir y emitir la notificación al receptor
            string resumen = dto.Contenido.Length > 60 ? dto.Contenido.Substring(0, 60) + "..." : dto.Contenido;
            string urlAccion = dto.IdEmisor == viaje.IdPasajero
                ? $"/chofer/viaje-activo/{viajeId}"
                : $"/viajes/{viajeId}";

            await CrearYEmitirNotificacionAsync(
            idUsuarioDestino: idReceptor,
           titulo: $"Nuevo mensaje en Viaje #MR-{viajeId}",
            mensaje: resumen,
            tipo: "CHAT",
            urlAccion: urlAccion);


            return Ok(new { mensaje = "Mensaje enviado correctamente." });
        }




        [HttpGet("viajes/{viajeId}/mensajes")]
        public async Task<ActionResult> ObtenerMensajes(int viajeId)
        {
            var viaje = await _context.Viajes.FindAsync(viajeId);
            if (viaje == null) return NotFound();

            var estadosActivos = EstadosViaje.Activos;
            if (!estadosActivos.Contains(viaje.Estado))
            {
                return BadRequest("No se pueden leer los mensajes de un viaje inactivo o cerrado.");
            }

            var chat = await _chatRepo.ObtenerPorViajeId(viajeId);
            if (chat == null)
            {
                return Ok(new List<MensajeDTO>()); 
            }
            var mensajesEntidad = await _mensajeRepo.ObtenerPorChatId(chat.Id);

 
            var mensajesDTO = mensajesEntidad.Select(m => new MensajeDTO
            {
                Id = m.Id,
                IdEmisor = m.IdEmisor,
                IdDestinatario   = m.IdDestinatario,
                Contenido = m.Contenido,
                EnviadoEn = m.EnviadoEn
            }).ToList();

            return Ok(mensajesDTO);
        }
    }
}