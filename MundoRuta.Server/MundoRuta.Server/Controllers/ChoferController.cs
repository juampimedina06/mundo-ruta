using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MundoRuta.BD.Datos;
using MundoRuta.BD.Datos.Entity;
using MundoRuta.Server.Hubs;
using MundoRuta.Server.Servicios;
using MundoRuta.Shared;
using MundoRuta.Shared.DTO;
using MundoRuta.Shared.DTO.Realtime;

namespace MundoRuta.Server.Controllers
{
    [Route("api/chofer")]
    [ApiController]
    public class ChoferController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IHubContext<ViajeHub> _hubContext;
        private readonly INotificacionEmisor _notificador;
        private readonly IUbicacionViajeStore _ubicacionStore;

        public ChoferController(
            AppDbContext context,
            IHubContext<ViajeHub> hubContext,
            INotificacionEmisor notificador,
            IUbicacionViajeStore ubicacionStore)
        {
            _context = context;
            _hubContext = hubContext;
            _notificador = notificador;
            _ubicacionStore = ubicacionStore;
        }

        private async Task<Chofer?> ResolverChoferAsync(int id)
        {
            return await _context.Choferes
                .Include(c => c.Prestador)
                .Include(c => c.Usuario)
                .Where(c => c.IdUsuario == id || c.Id == id)
                .OrderByDescending(c => c.IdUsuario == id)
                .FirstOrDefaultAsync();
        }

        // GET {choferId}/viaje-activo: devuelve el viaje actual en curso (o el viajeId indicado si pertenece al chofer)
        [HttpGet("{choferId}/viaje-activo")]
        public async Task<ActionResult<ViajeChoferDTO>> GetViajeActivo(int choferId, [FromQuery] int? viajeId = null)
        {
            Chofer? chofer = await ResolverChoferAsync(choferId);
            if (chofer == null)
            {
                return NotFound("Chofer no encontrado.");
            }

            string[] estadosActivos = EstadosViaje.Activos;

            Viaje? viaje = null;
            if (viajeId.HasValue && viajeId.Value > 0)
            {
                viaje = await _context.Viajes
                    .Include(v => v.Pasajero)
                    .Include(v => v.Usuario)
                    .FirstOrDefaultAsync(v => v.Id == viajeId.Value && v.IdChofer == chofer.Id);
            }

            viaje ??= await _context.Viajes
                .Include(v => v.Pasajero)
                .Include(v => v.Usuario)
                .Where(v => v.IdChofer == chofer.Id && estadosActivos.Contains(v.Estado))
                .OrderByDescending(v => v.Id)
                .FirstOrDefaultAsync();

            if (viaje == null)
            {
                return NotFound("No hay ningún viaje activo para este chofer.");
            }

            string nombrePrestador = viaje.Usuario != null
                ? (string.IsNullOrWhiteSpace(viaje.Usuario.RazonSocial)
                    ? $"{viaje.Usuario.Nombre} {viaje.Usuario.Apellido}".Trim()
                    : viaje.Usuario.RazonSocial)
                : string.Empty;

            var dto = new ViajeChoferDTO
            {
                Id = viaje.Id,
                Origen = viaje.Origen,
                Destino = viaje.Destino,
                Estado = viaje.Estado,
                Fecha = viaje.Fecha,
                Hora = viaje.Hora,
                Monto = viaje.Monto,
                MetodoDePago = viaje.MetodoDePago ?? string.Empty,
                DetalleCarga = viaje.DetalleCarga,
                EsCubierto = viaje.EsCubierto,
                UsaBaulera = viaje.UsaBaulera,
                LlevaAcompanante = viaje.LlevaAcompanante,
                DniReceptor = viaje.DniReceptor ?? string.Empty,
                IdPasajero = viaje.IdPasajero,
                NombrePasajero = viaje.Pasajero != null
                    ? $"{viaje.Pasajero.Nombre} {viaje.Pasajero.Apellido}".Trim()
                    : string.Empty,
                TelefonoPasajero = viaje.Pasajero?.Telefono,
                IdChofer = chofer.Id,
                IdPrestador = viaje.IdUsuario,
                NombrePrestador = nombrePrestador
            };

            return Ok(dto);
        }

        // PUT viajes/{id}/avanzar-estado: Máquina de estados secuencial
        [HttpPut("viajes/{id}/avanzar-estado")]
        public async Task<ActionResult> AvanzarEstadoViaje(int id)
        {
            Viaje? viaje = await _context.Viajes.FindAsync(id);
            if (viaje == null)
            {
                return NotFound("Viaje no encontrado.");
            }

            switch (EstadosViaje.Normalizar(viaje.Estado))
            {
                case "asignado":
                    viaje.Estado = EstadosViaje.CargaSubida;
                    break;
                case "carga-subida":
                    viaje.Estado = EstadosViaje.EnTransito;
                    break;
                case "en-transito":
                    viaje.Estado = EstadosViaje.LlegadaDestino;
                    break;
                case "llegada-destino":
                    return BadRequest("El viaje ya llegó a destino. El siguiente paso es validar la entrega.");
                default:
                    return BadRequest($"Estado actual '{viaje.Estado}' no es válido para avanzar.");
            }

            await _context.SaveChangesAsync();
            await NotificarEstadoAsync(viaje, $"Estado avanzado correctamente a: {viaje.Estado}");

            string textoEtapa = EstadosViaje.Normalizar(viaje.Estado) switch
            {
                "carga-subida" => $"Viaje #MR-{viaje.Id}: carga subida",
                "en-transito" => $"Viaje #MR-{viaje.Id}: en tránsito",
                "llegada-destino" => $"Viaje #MR-{viaje.Id}: llegada a destino",
                _ => string.Empty
            };

            if (!string.IsNullOrEmpty(textoEtapa))
            {
                await NotificarEtapaAsync(viaje, textoEtapa);
            }

            return Ok(new { mensaje = $"Estado avanzado correctamente a: {viaje.Estado}", estado = viaje.Estado });
        }

        // POST viajes/{id}/validar-entrega: Valida DNI y finaliza el viaje
        [HttpPost("viajes/{id}/validar-entrega")]
        public async Task<ActionResult> ValidarEntrega(int id, [FromBody] ValidarEntregaDTO dto)
        {
            Viaje? viaje = await _context.Viajes
                .Include(v => v.Chofer)
                .Include(v => v.Usuario)
                .Include(v => v.Pasajero)
                .FirstOrDefaultAsync(v => v.Id == id);

            if (viaje == null)
            {
                return NotFound("Viaje no encontrado.");
            }

            string dniEsperado = (viaje.DniReceptor ?? string.Empty).Trim();
            string dniRecibido = (dto.DniIngresado ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(dniRecibido) || !string.Equals(dniEsperado, dniRecibido, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("DNI inválido.");
            }

            viaje.Estado = EstadosViaje.Finalizado;
            viaje.CalificadoPorChofer = true;

            if (viaje.Chofer != null)
            {
                viaje.Chofer.Estado = "DISPONIBLE";
            }

            if (dto.PuntajePasajero > 0)
            {
                int emisorCalificacionId = viaje.Chofer != null && viaje.Chofer.IdUsuario > 0
                    ? viaje.Chofer.IdUsuario
                    : viaje.IdUsuario;

                var calificacion = new Calificacion
                {
                    IdViaje = viaje.Id,
                    IdUsuario = emisorCalificacionId,
                    IdUsuarioPrestador = viaje.IdPasajero,
                    Viaje = viaje,
                    Puntaje = Math.Clamp(dto.PuntajePasajero, 1, 5),
                    Comentario = dto.Comentario ?? string.Empty
                };
                _context.Calificaciones.Add(calificacion);
            }

            await _context.SaveChangesAsync();
            await NotificarEstadoAsync(viaje, "Entrega validada exitosamente. Viaje finalizado.");

            await NotificarEtapaAsync(viaje, $"Viaje #MR-{viaje.Id} finalizado");

            return Ok(new { mensaje = "Entrega validada exitosamente. Viaje finalizado." });
        }

        // GET {choferId}/historial: lista viajes completados
        [HttpGet("{choferId}/historial")]
        public async Task<ActionResult<List<ChoferViajeHistorialDTO>>> GetHistorial(int choferId)
        {
            Chofer? chofer = await ResolverChoferAsync(choferId);
            if (chofer == null)
            {
                return NotFound("Chofer no encontrado.");
            }

            string[] estadosFinalizados = EstadosViaje.Finalizados;

            var viajesCompletados = await _context.Viajes
                .Where(v => v.IdChofer == chofer.Id && estadosFinalizados.Contains(v.Estado))
                .OrderByDescending(v => v.Fecha)
                .ThenByDescending(v => v.Id)
                .Select(v => new ChoferViajeHistorialDTO
                {
                    Id = v.Id,
                    Origen = v.Origen,
                    Destino = v.Destino,
                    Monto = v.Monto,
                    FechaFormateada = v.Fecha.ToString("dd/MM/yyyy"),
                    Estado = v.Estado
                })
                .ToListAsync();

            return Ok(viajesCompletados);
        }

        // GET {choferId}/perfil: obtiene datos, foto, empresa y promedio
        [HttpGet("{choferId}/perfil")]
        public async Task<ActionResult<ChoferPerfilDTO>> GetPerfil(int choferId)
        {
            Chofer? chofer = await ResolverChoferAsync(choferId);
            if (chofer == null)
            {
                return NotFound("Chofer no encontrado.");
            }

            var puntajes = await _context.Calificaciones
                .Include(c => c.Viaje)
                .Where(c => c.Viaje.IdChofer == chofer.Id && c.IdUsuarioPrestador == chofer.IdPrestador)
                .Select(c => c.Puntaje)
                .ToListAsync();

            double promedio = puntajes.Count > 0 ? puntajes.Average() : 0.0;

            string empresa = chofer.Prestador != null
                ? (string.IsNullOrWhiteSpace(chofer.Prestador.RazonSocial)
                    ? $"{chofer.Prestador.Nombre} {chofer.Prestador.Apellido}".Trim()
                    : chofer.Prestador.RazonSocial)
                : "Independiente";

            var perfilDto = new ChoferPerfilDTO
            {
                Id = chofer.Id,
                IdUsuario = chofer.IdUsuario,
                Nombre = chofer.Nombre,
                Apellido = chofer.Apellido,
                Licencia = chofer.Licencia,
                Estado = chofer.Estado,
                Telefono = chofer.Telefono,
                FotoPerfil = chofer.FotoPerfil,
                Empresa = empresa,
                PromedioCalificacion = Math.Round(promedio, 1),
                TotalCalificaciones = puntajes.Count
            };

            return Ok(perfilDto);
        }

        // PUT {choferId}/perfil: actualiza datos personales de forma segura
        [HttpPut("{choferId}/perfil")]
        [RequestSizeLimit(10_485_760)]
        public async Task<ActionResult> ActualizarPerfil(int choferId, [FromBody] ActualizarPerfilDTO dto)
        {
            Chofer? chofer = await ResolverChoferAsync(choferId);
            if (chofer == null)
            {
                return NotFound("Chofer no encontrado.");
            }

            if (!string.IsNullOrEmpty(dto.Nombre)) chofer.Nombre = dto.Nombre;
            if (!string.IsNullOrEmpty(dto.Apellido)) chofer.Apellido = dto.Apellido;
            if (!string.IsNullOrEmpty(dto.Telefono)) chofer.Telefono = dto.Telefono;
            if (dto.FotoPerfil is not null)
            {
                chofer.FotoPerfil = string.IsNullOrWhiteSpace(dto.FotoPerfil)
                    ? null
                    : dto.FotoPerfil.Trim();
            }

            await _context.SaveChangesAsync();

            return Ok(new { mensaje = "Perfil actualizado correctamente." });
        }

        private async Task NotificarEstadoAsync(Viaje viaje, string mensaje)
        {
            var estadoDto = new EstadoViajeActualizadoDTO
            {
                IdViaje = viaje.Id,
                Estado = viaje.Estado,
                Mensaje = mensaje
            };

            await _hubContext.Clients.Group($"viaje_{viaje.Id}").SendAsync("EstadoViajeActualizado", estadoDto);

            if (viaje.IdUsuario > 0)
            {
                await _hubContext.Clients.Group($"prestador_{viaje.IdUsuario}").SendAsync("EstadoViajeActualizado", estadoDto);
            }

            if (viaje.IdPasajero > 0)
            {
                await _hubContext.Clients.Group($"pasajero_{viaje.IdPasajero}").SendAsync("EstadoViajeActualizado", estadoDto);
            }

            if (viaje.IdChofer > 0)
            {
                await _hubContext.Clients.Group($"chofer_{viaje.IdChofer}").SendAsync("EstadoViajeActualizado", estadoDto);
            }
        }




        // GET api/chofer/viajes/{viajeId}/ubicacion: devuelve la última posición GPS reportada para el viaje
        [HttpGet("viajes/{viajeId:int}/ubicacion")]
        public async Task<ActionResult<UbicacionChoferActualizadoDTO>> ObtenerUbicacionViaje(int viajeId)
        {
            if (viajeId <= 0)
            {
                return BadRequest("Id de viaje inválido.");
            }

            UbicacionChoferActualizadoDTO? ultima = null;

            var infoViaje = await _context.Viajes
                .AsNoTracking()
                .Include(v => v.Chofer)
                .Where(v => v.Id == viajeId)
                .Select(v => new
                {
                    v.Estado,
                    v.IdChofer,
                    IdUsuarioChofer = v.Chofer != null ? v.Chofer.IdUsuario : 0
                })
                .FirstOrDefaultAsync();

            if (infoViaje is not null)
            {
                string norm = EstadosViaje.Normalizar(infoViaje.Estado);
                if (norm == "asignado" || norm == "carga-subida" || norm == "en-transito" || norm == "llegada-destino")
                {
                    ultima = _ubicacionStore.ObtenerMasReciente(viajeId, infoViaje.IdChofer, infoViaje.IdUsuarioChofer);
                }
            }
            else
            {
                ultima = _ubicacionStore.Obtener(viajeId);
            }

            if (ultima is null)
            {
                return NoContent();
            }

            return Ok(ultima);
        }

        // PUT api/chofer/ubicacion: actualiza la ubicación del chofer y la difunde a sus viajes activos
        [HttpPut("ubicacion")]
        public async Task<IActionResult> ActualizarUbicacionChofer([FromBody] UbicacionGpsDTO dto)
        {
            if (dto is null || !dto.IdChofer.HasValue || dto.IdChofer.Value <= 0 || !_ubicacionStore.EsCoordenadaValida(dto.Latitud, dto.Longitud))
            {
                return BadRequest("Datos de ubicación inválidos.");
            }

            Chofer? chofer = await ResolverChoferAsync(dto.IdChofer.Value);
            int? idChoferEntidad = chofer?.Id ?? dto.IdChofer;
            int? idUsuarioChofer = chofer?.IdUsuario;

            UbicacionChoferActualizadoDTO evento = _ubicacionStore.Guardar(
                dto,
                idChoferEntidad,
                idUsuarioChofer);

            await DifundirUbicacionAViajesActivosAsync(dto, evento, idChoferEntidad, idUsuarioChofer);

            return Ok(evento);
        }

        // PUT api/chofer/viajes/{viajeId}/ubicacion: actualiza y difunde la posición GPS del chofer
        [HttpPut("viajes/{viajeId:int}/ubicacion")]
        public async Task<IActionResult> ActualizarUbicacionViaje(int viajeId, [FromBody] UbicacionGpsDTO dto)
        {
            if (viajeId <= 0 || dto is null || !_ubicacionStore.EsCoordenadaValida(dto.Latitud, dto.Longitud))
            {
                return BadRequest("Coordenadas GPS inválidas.");
            }

            dto.IdViaje = viajeId;

            int? idChoferEntidad = null;
            int? idUsuarioChofer = null;

            var viajeInfo = await _context.Viajes
                .AsNoTracking()
                .Include(v => v.Chofer)
                .Where(v => v.Id == viajeId)
                .Select(v => new
                {
                    v.IdChofer,
                    IdUsuarioChofer = v.Chofer != null ? v.Chofer.IdUsuario : 0,
                    v.IdPasajero,
                    v.IdUsuario
                })
                .FirstOrDefaultAsync();

            if (viajeInfo is not null)
            {
                if (viajeInfo.IdChofer.HasValue && viajeInfo.IdChofer.Value > 0)
                {
                    idChoferEntidad = viajeInfo.IdChofer.Value;
                }
                if (viajeInfo.IdUsuarioChofer > 0)
                {
                    idUsuarioChofer = viajeInfo.IdUsuarioChofer;
                }
                _ubicacionStore.GuardarParticipantes(viajeId, viajeInfo.IdPasajero, viajeInfo.IdUsuario);
            }

            if (!idChoferEntidad.HasValue && dto.IdChofer.HasValue && dto.IdChofer.Value > 0)
            {
                Chofer? chofer = await ResolverChoferAsync(dto.IdChofer.Value);
                if (chofer is not null)
                {
                    idChoferEntidad = chofer.Id;
                    idUsuarioChofer = chofer.IdUsuario;
                }
                else
                {
                    idChoferEntidad = dto.IdChofer.Value;
                }
            }

            UbicacionChoferActualizadoDTO evento = _ubicacionStore.Guardar(dto, idChoferEntidad, idUsuarioChofer);

            await DifundirUbicacionAViajesActivosAsync(dto, evento, idChoferEntidad, idUsuarioChofer);

            return Ok(evento);
        }

        private async Task DifundirUbicacionAViajesActivosAsync(
            UbicacionGpsDTO dto,
            UbicacionChoferActualizadoDTO eventoBase,
            int? idChoferEntidad,
            int? idUsuarioChofer)
        {
            var viajesDestino = new Dictionary<int, (int IdPasajero, int IdPrestador)>();

            if (dto.IdViaje > 0)
            {
                _ubicacionStore.TryObtenerParticipantes(dto.IdViaje, out int idPasajero, out int idPrestador);
                viajesDestino[dto.IdViaje] = (idPasajero, idPrestador);
            }

            if (idChoferEntidad.HasValue && idChoferEntidad.Value > 0)
            {
                string[] estadosActivos = EstadosViaje.Activos;
                var activosChofer = await _context.Viajes
                    .AsNoTracking()
                    .Where(v => v.IdChofer == idChoferEntidad.Value && estadosActivos.Contains(v.Estado))
                    .Select(v => new { v.Id, v.IdPasajero, v.IdUsuario })
                    .ToListAsync();

                foreach (var activo in activosChofer)
                {
                    _ubicacionStore.GuardarParticipantes(activo.Id, activo.IdPasajero, activo.IdUsuario);
                    viajesDestino[activo.Id] = (activo.IdPasajero, activo.IdUsuario);
                }
            }

            foreach (KeyValuePair<int, (int IdPasajero, int IdPrestador)> destino in viajesDestino)
            {
                int idViajeObjetivo = destino.Key;
                int idPasajeroObjetivo = destino.Value.IdPasajero;
                int idPrestadorObjetivo = destino.Value.IdPrestador;

                UbicacionChoferActualizadoDTO eventoViaje;
                if (idViajeObjetivo == dto.IdViaje)
                {
                    eventoViaje = eventoBase;
                }
                else
                {
                    UbicacionGpsDTO dtoClon = new UbicacionGpsDTO
                    {
                        IdViaje = idViajeObjetivo,
                        IdChofer = idChoferEntidad,
                        Latitud = dto.Latitud,
                        Longitud = dto.Longitud,
                        Rumbo = dto.Rumbo,
                        VelocidadKmh = dto.VelocidadKmh,
                        PrecisionMetros = dto.PrecisionMetros,
                        EsSimulada = dto.EsSimulada,
                        FechaHora = eventoBase.FechaHora
                    };
                    eventoViaje = _ubicacionStore.Guardar(dtoClon, idChoferEntidad, idUsuarioChofer);
                }

                await _hubContext.Clients.Group($"viaje_{idViajeObjetivo}").SendAsync("UbicacionChoferActualizada", eventoViaje);

                if (idPasajeroObjetivo > 0)
                {
                    await _hubContext.Clients.Group($"pasajero_{idPasajeroObjetivo}").SendAsync("UbicacionChoferActualizada", eventoViaje);
                }

                if (idPrestadorObjetivo > 0)
                {
                    await _hubContext.Clients.Group($"prestador_{idPrestadorObjetivo}").SendAsync("UbicacionChoferActualizada", eventoViaje);
                }
            }
        }

        private async Task NotificarEtapaAsync(Viaje viaje, string texto)
        {
            string titulo = "Estado del viaje";

            await _notificador.CrearYEmitirAsync(viaje.IdPasajero, titulo, texto, "VIAJE", $"/viajes/{viaje.Id}");
            await _notificador.CrearYEmitirAsync(viaje.IdUsuario, titulo, texto, "VIAJE", "/prestador/viajes");
        }





    }
}
