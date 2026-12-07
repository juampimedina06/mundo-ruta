using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MundoRuta.BD.Datos;
using MundoRuta.BD.Datos.Entity;
using MundoRuta.Repositorio.Repositorios;
using MundoRuta.Server.Hubs;
using MundoRuta.Server.Servicios;
using MundoRuta.Shared;
using MundoRuta.Shared.DTO;
using MundoRuta.Shared.DTO.Realtime;

namespace MundoRuta.Server.Controllers
{
    [ApiController]
    [Route("api/pasajero")]
    public class PasajeroController : ControllerBase
    {
        private readonly IViajeRepositorio repositorio;
        private readonly AppDbContext _context;
        private readonly IHubContext<ViajeHub> _hubContext;
        private readonly INotificacionEmisor _notificador;
        private readonly IUbicacionViajeStore _ubicacionStore;

        public PasajeroController(
            IViajeRepositorio repositorio,
            AppDbContext context,
            IHubContext<ViajeHub> hubContext,
            INotificacionEmisor notificador,
            IUbicacionViajeStore ubicacionStore)
        {
            this.repositorio = repositorio;
            _context = context;
            _hubContext = hubContext;
            _notificador = notificador;
            _ubicacionStore = ubicacionStore;
        }

        [HttpPut("viajes/{id:int}/cancelar")]
        public async Task<IActionResult> CancelarViaje(int id, CancelarViajeDTO dto)
        {
            var viaje = await repositorio.ObtenerPorId(id);

            if (viaje == null)
            {
                return NotFound("El viaje no existe");
            }

            if (viaje.Estado == EstadosViaje.Cancelado) // Verifica si el viaje ya fue cancelado.
            {
                return BadRequest("El viaje ya está cancelado");
            }

            if (viaje.Estado == EstadosViaje.Finalizado ||
                viaje.Estado == EstadosViaje.EnTransito ||
                viaje.Estado == EstadosViaje.CargaSubida ||
                viaje.Estado == EstadosViaje.LlegadaDestino)
            {
                return BadRequest("No se puede cancelar un viaje que ya está en curso o finalizado.");
            }

            var fechaHoraViaje = viaje.Fecha.Date + viaje.Hora;

            if (fechaHoraViaje <= DateTime.Now.AddMinutes(30))
            {
                return BadRequest(
                    "No se puede cancelar el viaje con menos de 30 minutos de anticipación");
            }

            viaje.Estado = EstadosViaje.Cancelado; // Cambia el estado del viaje a cancelado.
            viaje.MotivoCancelacion = dto.Motivo;

            await repositorio.Update(viaje);

            var estadoDto = new EstadoViajeActualizadoDTO
            {
                IdViaje = viaje.Id,
                Estado = EstadosViaje.Cancelado,
                Mensaje = "El viaje ha sido cancelado por el pasajero"
            };

            await _hubContext.Clients.Group($"viaje_{viaje.Id}")
                .SendAsync("EstadoViajeActualizado", estadoDto);

            bool tienePrestadorAsignado = false;
            if (viaje.IdUsuario > 0)
            {
                var prestador = await _context.Usuarios
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == viaje.IdUsuario && u.Rol == Roles.Prestador);

                if (prestador != null)
                {
                    tienePrestadorAsignado = true;
                    await _hubContext.Clients.Group($"prestador_{viaje.IdUsuario}")
                        .SendAsync("EstadoViajeActualizado", estadoDto);
                }
            }

            string textoCancelado = $"Viaje #MR-{viaje.Id} cancelado";

            if (tienePrestadorAsignado)
            {
                await _notificador.CrearYEmitirAsync(
                    viaje.IdUsuario, "Viaje cancelado", textoCancelado, "VIAJE", "/prestador/viajes");
            }

            int usuarioChofer = await ObtenerUsuarioIdChoferAsync(viaje.IdChofer);
            if (usuarioChofer > 0)
            {
                await _notificador.CrearYEmitirAsync(
                    usuarioChofer, "Viaje cancelado", textoCancelado, "VIAJE", "/chofer/home");
            }

            return Ok(new { mensaje = "Viaje cancelado con éxito" });
        }

        [HttpPost("viajes/solicitudes")]
        public async Task<IActionResult> SolicitarViaje(SolicitarViajeDTO dto)
        {
            decimal porcentajeRecargo = 15m;
            var configRecargo = await _context.ConfiguracionesSistema.FirstOrDefaultAsync(c => c.Clave == "RECARGO_ACOMPANANTE_PORCENTAJE");
            if (configRecargo != null)
            {
                if (decimal.TryParse(configRecargo.Valor.Replace(",", "."), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out decimal pCfgInv))
                {
                    porcentajeRecargo = pCfgInv;
                }
                else if (decimal.TryParse(configRecargo.Valor, out decimal pCfgLoc))
                {
                    porcentajeRecargo = pCfgLoc;
                }
            }

            decimal montoCalculado = dto.Monto;
            if (dto.LlevaAcompanante)
            {
                montoCalculado = decimal.Round(dto.Monto * (1 + (porcentajeRecargo / 100m)), 2);
            }

            var viaje = new Viaje()
            {
                Origen = dto.Origen,
                Destino = dto.Destino,
                TipoSolicitud = dto.TipoSolicitud,
                Estado = EstadosViaje.Buscando, // El viaje comienza buscando un prestador.
                EstadoPago = "PENDIENTE",
                MetodoDePago = "EFECTIVO",
                Fecha = dto.Fecha,
                Hora = dto.Hora,
                EquipajeCarga = dto.EquipajeCarga,
                EsCubierto = dto.EsCubierto,
                UsaBaulera = dto.UsaBaulera,
                LlevaAcompanante = dto.LlevaAcompanante,
                DniReceptor = dto.DniReceptor ?? string.Empty,
                DetalleCarga = dto.detalleCarga,
                Monto = montoCalculado,
                MontoEstimado = montoCalculado,
                IdSolicitante = dto.IdSolicitante,
                IdPasajero = dto.IdPasajero,
                IdUsuario = dto.IdUsuario,
                IdServicio = dto.IdServicio,
                IdChofer = dto.IdChofer,
                IdVehiculo = dto.IdVehiculo,
                FechaHoraReserva = DateTime.Now
            };

            await repositorio.InsertarConServicio(viaje); // Insertar el viaje y crear el servicio si no existe

            return Ok(new { mensaje = "Solicitud de viaje creada", id = viaje.Id, monto = montoCalculado });
        }

        [HttpPut("viajes/{id:int}/responder-contraoferta")]
        public async Task<IActionResult> ResponderContraOferta(int id, [FromBody] ResponderContraOfertaDTO dto)
        {
            var viaje = await repositorio.ObtenerPorId(id);

            if (viaje == null)
            {
                return NotFound("El viaje no existe");
            }

            if (viaje.Estado != EstadosViaje.Contraofertado)
            {
                return BadRequest("La contraoferta solo puede responderse cuando el viaje está contraofertado");
            }

            if (dto.Aceptar)
            {
                viaje.Estado = EstadosViaje.Asignado; // Si el pasajero acepta, el viaje queda asignado.
            }
            else
            {
                viaje.Estado = EstadosViaje.Cancelado;  // Si el pasajero rechaza la contraoferta, se cancela el viaje.
            }

            await repositorio.Update(viaje);

            string tituloResp = dto.Aceptar ? "Viaje confirmado" : "Viaje cancelado";
            string textoResp = dto.Aceptar
                ? $"Viaje #MR-{id} confirmado/asignado"
                : $"Viaje #MR-{id} cancelado";

            if (viaje.IdUsuario > 0)
            {
                await _notificador.CrearYEmitirAsync(
                    viaje.IdUsuario, tituloResp, textoResp, "VIAJE", "/prestador/viajes");
            }

            int usuarioChoferResp = await ObtenerUsuarioIdChoferAsync(viaje.IdChofer);
            await _notificador.CrearYEmitirAsync(
                usuarioChoferResp, tituloResp, textoResp, "VIAJE", dto.Aceptar ? $"/chofer/viaje-activo/{id}" : "/chofer/home");

            if (dto.Aceptar)
            {
                ViajeAsignadoDTO asignadoRespDto = new ViajeAsignadoDTO
                {
                    IdViaje = viaje.Id,
                    IdPrestador = viaje.IdUsuario,
                    IdChofer = viaje.IdChofer > 0 ? viaje.IdChofer : null,
                    Monto = viaje.Monto,
                    Estado = viaje.Estado
                };

                await _hubContext.Clients.Group($"viaje_{viaje.Id}").SendAsync("ViajeAsignado", asignadoRespDto);
                if (viaje.IdUsuario > 0)
                {
                    await _hubContext.Clients.Group($"prestador_{viaje.IdUsuario}").SendAsync("ViajeAsignado", asignadoRespDto);
                }
                if (viaje.IdChofer > 0)
                {
                    await _hubContext.Clients.Group($"chofer_{viaje.IdChofer}").SendAsync("ViajeAsignado", asignadoRespDto);
                }
                if (usuarioChoferResp > 0 && usuarioChoferResp != viaje.IdChofer)
                {
                    await _hubContext.Clients.Group($"chofer_{usuarioChoferResp}").SendAsync("ViajeAsignado", asignadoRespDto);
                }
                if (viaje.IdPasajero > 0)
                {
                    await _hubContext.Clients.Group($"pasajero_{viaje.IdPasajero}").SendAsync("ViajeAsignado", asignadoRespDto);
                }

                UbicacionChoferActualizadoDTO? ubiInicialResp = _ubicacionStore.ObtenerPorChofer(viaje.IdChofer, usuarioChoferResp, viaje.Id);
                if (ubiInicialResp is not null)
                {
                    await _hubContext.Clients.Group($"viaje_{viaje.Id}").SendAsync("UbicacionChoferActualizada", ubiInicialResp);
                    if (viaje.IdPasajero > 0)
                    {
                        await _hubContext.Clients.Group($"pasajero_{viaje.IdPasajero}").SendAsync("UbicacionChoferActualizada", ubiInicialResp);
                    }
                    if (viaje.IdUsuario > 0)
                    {
                        await _hubContext.Clients.Group($"prestador_{viaje.IdUsuario}").SendAsync("UbicacionChoferActualizada", ubiInicialResp);
                    }
                }
            }

            return Ok(new
            {
                mensaje = dto.Aceptar ? "Contraoferta aceptada" : "Contraoferta rechazada"
            });
        }

        [HttpGet("{usuarioId:int}/viajes")]
        public async Task<ActionResult<List<ListadoViajeDTO>>> ViajesSolicitados(int usuarioId, string? estado = null) // Obtiene los viajes del usuario, filtrando por estado si se indica.
        {
            var lista = await repositorio.ObtenerPorUsuario(usuarioId, estado);

            var listaDTO = lista.Select(v => new ListadoViajeDTO
            {
                Id = v.Id,
                Origen = v.Origen,
                Destino = v.Destino,
                TipoSolicitud = v.TipoSolicitud,
                Estado = v.Estado,
                EstadoPago = v.EstadoPago,
                Fecha = v.Fecha,
                Hora = v.Hora,
                Monto = v.Monto,
                MontoEstimado = v.MontoEstimado,
                MetodoDePago = v.MetodoDePago,
                EquipajeCarga = v.EquipajeCarga,
                DniReceptor = v.DniReceptor ?? string.Empty,
                FechaHoraReserva = v.FechaHoraReserva
            }).ToList();

            return Ok(listaDTO);
        }

        [HttpGet("{usuarioId:int}/viajes/{viajeId:int}")]
        public async Task<ActionResult<ViajeDetalladoDTO>> GetViajeDetalle(int usuarioId, int viajeId)
        {
            var v = await repositorio.ObtenerDetalle(viajeId, usuarioId, false);

            if (v == null)
            {
                return NotFound(new { mensaje = "Viaje no encontrado" });
            }

            // 1. EL BLOQUEO QUE PIDE EL TICKET: 
            // Si el viaje está finalizado y todavía no lo calificó, le cortamos el paso.
            if (EstadosViaje.Normalizar(v.Estado) == "finalizado" && !v.CalificadoPorPasajero)
            {
                return StatusCode(403, new
                {
                    mensaje = "Acceso denegado. Debe calificar el viaje para ver el detalle.",
                    requiereCalificacion = true,
                    usuarioPrestadorId = v.IdUsuario,
                    viajeId = v.Id
                });
            }

            string normEstado = EstadosViaje.Normalizar(v.Estado);
            bool viajeConSeguimiento = normEstado == "asignado"
                || normEstado == "carga-subida"
                || normEstado == "en-transito"
                || normEstado == "llegada-destino";

            UbicacionChoferActualizadoDTO? ultimaUbicacion = viajeConSeguimiento
                ? _ubicacionStore.ObtenerMasReciente(v.Id, v.IdChofer, v.Chofer?.IdUsuario)
                : null;

            var dto = new ViajeDetalladoDTO
            {
                Id = v.Id,
                Origen = v.Origen,
                Destino = v.Destino,
                TipoSolicitud = v.TipoSolicitud,
                Estado = v.Estado,
                EstadoPago = v.EstadoPago,
                Fecha = v.Fecha,
                Hora = v.Hora,
                FechaHoraReserva = v.FechaHoraReserva,
                Monto = v.Monto,
                MontoEstimado = v.MontoEstimado,
                MetodoDePago = v.MetodoDePago,
                EquipajeCarga = v.EquipajeCarga,
                DetalleCarga = v.DetalleCarga,
                DniReceptor = v.DniReceptor ?? string.Empty,
                MotivoCancelacion = v.MotivoCancelacion,
                IdPasajero = v.IdPasajero,
                NombrePasajero = string.IsNullOrWhiteSpace(v.Pasajero?.Nombre) && string.IsNullOrWhiteSpace(v.Pasajero?.Apellido)
                    ? (v.Pasajero?.Email ?? string.Empty)
                    : ((v.Pasajero?.Nombre ?? string.Empty) + " " + (v.Pasajero?.Apellido ?? string.Empty)).Trim(),
                IdUsuario = v.Usuario?.Rol == Roles.Prestador ? v.IdUsuario : 0,
                NombrePrestador = v.Usuario?.Rol == Roles.Prestador
                    ? (string.IsNullOrWhiteSpace(v.Usuario.RazonSocial)
                        ? ((v.Usuario.Nombre ?? string.Empty) + " " + (v.Usuario.Apellido ?? string.Empty)).Trim()
                        : v.Usuario.RazonSocial)
                    : string.Empty,
                IdChofer = v.IdChofer,
                NombreChofer = string.IsNullOrWhiteSpace(v.Chofer?.Nombre) && string.IsNullOrWhiteSpace(v.Chofer?.Apellido)
                    ? (v.Chofer?.Usuario?.Email ?? string.Empty)
                    : ((v.Chofer?.Nombre ?? string.Empty) + " " + (v.Chofer?.Apellido ?? string.Empty)).Trim(),
                IdVehiculo = v.IdVehiculo,
                Patente = v.Vehiculo?.Patente,
                Marca = v.Vehiculo?.Marca,
                CalificadoPorPasajero = v.CalificadoPorPasajero,
                LatitudActualChofer = ultimaUbicacion?.Latitud,
                LongitudActualChofer = ultimaUbicacion?.Longitud,
                UltimaActualizacionGps = ultimaUbicacion?.FechaHora
            };

            return Ok(dto);
        }

        [HttpGet("viajes/{id:int}/ofertas")]
        public async Task<ActionResult<List<OfertaViajeDTO>>> GetOfertas(int id)
        {
            var viaje = await repositorio.ObtenerPorId(id);
            if (viaje == null)
            {
                return NotFound("EL VIAJE NO EXISTE");
            }

            var ofertas = await _context.OfertasViajes
                .Include(o => o.Prestador)
                .Where(o => o.IdViaje == id && o.EstadoOferta == "ACTIVA")
                .OrderBy(o => o.MontoOfertado)
                .ToListAsync();

            if (!ofertas.Any())
            {
                return Ok(new List<OfertaViajeDTO>());
            }

            var prestadorIds = ofertas.Select(o => o.IdPrestador).Distinct().ToList();
            var promedios = await _context.Calificaciones
                .Where(c => prestadorIds.Contains(c.IdUsuarioPrestador))
                .GroupBy(c => c.IdUsuarioPrestador)
                .Select(g => new { IdPrestador = g.Key, Promedio = g.Average(x => (double)x.Puntaje), Total = g.Count() })
                .ToListAsync();

            decimal montoMinimo = ofertas.Min(o => o.MontoOfertado);
            double promedioMaximo = promedios.Any() ? promedios.Max(p => p.Promedio) : 0;

            var resultado = ofertas.Select(o => {
                var promedio = promedios.FirstOrDefault(p => p.IdPrestador == o.IdPrestador)?.Promedio ?? 0;
                return new OfertaViajeDTO
                {
                    IdOferta = o.Id,
                    IdPrestador = o.IdPrestador,
                    NombrePrestador = o.Prestador != null ? (o.Prestador.RazonSocial ?? (o.Prestador.Nombre + " " + o.Prestador.Apellido)) : string.Empty,
                    MontoOfertado = o.MontoOfertado,
                    PromedioCalificacionPrestador = promedio,
                    EsMasBarata = o.MontoOfertado == montoMinimo,
                    EsMejorCalificado = promedioMaximo > 0 && Math.Abs(promedio - promedioMaximo) < 0.0001,
                    EsContraoferta = o.EsContraoferta,
                    EstadoOferta = o.EstadoOferta,
                    FechaOferta = o.FechaOferta
                };
            }).ToList();

            return Ok(resultado);
        }

        [HttpPut("viajes/{id:int}/seleccionar-oferta/{ofertaId:int}")]
        public async Task<IActionResult> SeleccionarOferta(int id, int ofertaId)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var viaje = await _context.Viajes.FirstOrDefaultAsync(v => v.Id == id);
                if (viaje == null)
                {
                    return NotFound("EL VIAJE NO EXISTE");
                }

                if (viaje.Estado != EstadosViaje.Buscando && viaje.Estado != EstadosViaje.Contraofertado)
                {
                    return BadRequest("EL VIAJE NO SE ENCUENTRA DISPONIBLE PARA SELECCIONAR OFERTA");
                }

                var ofertaSeleccionada = await _context.OfertasViajes
                    .Include(o => o.Prestador)
                    .FirstOrDefaultAsync(o => o.Id == ofertaId && o.IdViaje == id && o.EstadoOferta == "ACTIVA");

                if (ofertaSeleccionada == null)
                {
                    return BadRequest("LA OFERTA NO ES VÁLIDA O YA FUE PROCESADA");
                }

                viaje.Estado = EstadosViaje.Asignado;
                viaje.IdUsuario = ofertaSeleccionada.IdPrestador;
                if (ofertaSeleccionada.IdChoferPropuesto.HasValue && ofertaSeleccionada.IdChoferPropuesto.Value > 0)
                {
                    viaje.IdChofer = ofertaSeleccionada.IdChoferPropuesto.Value;
                }
                if (ofertaSeleccionada.IdVehiculoPropuesto.HasValue && ofertaSeleccionada.IdVehiculoPropuesto.Value > 0)
                {
                    viaje.IdVehiculo = ofertaSeleccionada.IdVehiculoPropuesto.Value;
                }
                viaje.Monto = ofertaSeleccionada.MontoOfertado;

                ofertaSeleccionada.EstadoOferta = "ACEPTADA";

                var otrasOfertas = await _context.OfertasViajes
                    .Where(o => o.IdViaje == id && o.EstadoOferta == "ACTIVA" && o.Id != ofertaId)
                    .ToListAsync();

                foreach (var o in otrasOfertas)
                {
                    o.EstadoOferta = "RECHAZADA";
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                var asignadoDto = new ViajeAsignadoDTO
                {
                    IdViaje = viaje.Id,
                    IdPrestador = ofertaSeleccionada.IdPrestador,
                    IdChofer = viaje.IdChofer > 0 ? viaje.IdChofer : ofertaSeleccionada.IdChoferPropuesto,
                    Monto = viaje.Monto,
                    Estado = viaje.Estado
                };
                int usuarioChoferSel = await ObtenerUsuarioIdChoferAsync(viaje.IdChofer);

                await _hubContext.Clients.Group($"viaje_{viaje.Id}").SendAsync("ViajeAsignado", asignadoDto);
                await _hubContext.Clients.Group($"prestador_{ofertaSeleccionada.IdPrestador}").SendAsync("ViajeAsignado", asignadoDto);
                if (viaje.IdChofer > 0)
                {
                    await _hubContext.Clients.Group($"chofer_{viaje.IdChofer}").SendAsync("ViajeAsignado", asignadoDto);
                }
                if (usuarioChoferSel > 0 && usuarioChoferSel != viaje.IdChofer)
                {
                    await _hubContext.Clients.Group($"chofer_{usuarioChoferSel}").SendAsync("ViajeAsignado", asignadoDto);
                }
                if (viaje.IdPasajero > 0)
                {
                    await _hubContext.Clients.Group($"pasajero_{viaje.IdPasajero}").SendAsync("ViajeAsignado", asignadoDto);
                }

                UbicacionChoferActualizadoDTO? ubiInicialChofer = _ubicacionStore.ObtenerPorChofer(viaje.IdChofer, usuarioChoferSel, viaje.Id);
                if (ubiInicialChofer is not null)
                {
                    await _hubContext.Clients.Group($"viaje_{viaje.Id}").SendAsync("UbicacionChoferActualizada", ubiInicialChofer);
                    if (viaje.IdPasajero > 0)
                    {
                        await _hubContext.Clients.Group($"pasajero_{viaje.IdPasajero}").SendAsync("UbicacionChoferActualizada", ubiInicialChofer);
                    }
                    await _hubContext.Clients.Group($"prestador_{ofertaSeleccionada.IdPrestador}").SendAsync("UbicacionChoferActualizada", ubiInicialChofer);
                }

                string textoAsignado = $"Viaje #MR-{viaje.Id} confirmado/asignado";
                await _notificador.CrearYEmitirAsync(
                    ofertaSeleccionada.IdPrestador, "Viaje confirmado", textoAsignado, "VIAJE", "/prestador/viajes");

                await _notificador.CrearYEmitirAsync(
                    usuarioChoferSel, "Viaje asignado", textoAsignado, "VIAJE", $"/chofer/viaje-activo/{viaje.Id}");

                return Ok(new { mensaje = "OFERTA SELECCIONADA CORRECTAMENTE", idViaje = viaje.Id, monto = viaje.Monto });
            }
            catch
            {
                await transaction.RollbackAsync();
                return BadRequest("ERROR AL SELECCIONAR LA OFERTA");
            }
        }

        private async Task<int> ObtenerUsuarioIdChoferAsync(int? idChofer)
        {
            if (idChofer == null || idChofer <= 0) return 0;

            var chofer = await _context.Choferes
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == idChofer.Value);

            return chofer?.IdUsuario ?? 0;
        }




    }
}