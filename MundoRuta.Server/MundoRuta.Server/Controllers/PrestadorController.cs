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

namespace MundoRuta.Server.Controllers;

[ApiController]
[Route("api/prestador")]
public class PrestadorController : ControllerBase
{
    private readonly IUsuarioRepositorio _usuarioRepositorio;
    private readonly IViajeRepositorio _viajeRepositorio;
    private readonly IChoferRepositorio _choferRepositorio;
    private readonly IVehiculoRepositorio _vehiculoRepositorio;
    private readonly IOfertaViajeRepositorio _ofertaViajeRepositorio;
    private readonly ICalificacionRepositorio _calificacionRepositorio;
    private readonly AppDbContext _context;
    private readonly IHubContext<ViajeHub> _hubContext;
    private readonly INotificacionEmisor _notificador;
    private readonly IUbicacionViajeStore _ubicacionStore;

    public PrestadorController(
        IUsuarioRepositorio usuarioRepositorio,
        IViajeRepositorio viajeRepositorio,
        IChoferRepositorio choferRepositorio,
        IVehiculoRepositorio vehiculoRepositorio,
        IOfertaViajeRepositorio ofertaViajeRepositorio,
        ICalificacionRepositorio calificacionRepositorio,
        MundoRuta.BD.Datos.AppDbContext context,
        IHubContext<ViajeHub> hubContext,
        INotificacionEmisor notificador,
        IUbicacionViajeStore ubicacionStore)
    {
        _usuarioRepositorio = usuarioRepositorio;
        _viajeRepositorio = viajeRepositorio;
        _choferRepositorio = choferRepositorio;
        _vehiculoRepositorio = vehiculoRepositorio;
        _ofertaViajeRepositorio = ofertaViajeRepositorio;
        _calificacionRepositorio = calificacionRepositorio;
        _context = context;
        _hubContext = hubContext;
        _notificador = notificador;
        _ubicacionStore = ubicacionStore;
    }

    // GET: lista de solicitudes pendientes
    [HttpGet("{prestadorId:int}/solicitudes")]
    public async Task<ActionResult> GetSolicitudes(int prestadorId, [FromQuery] string? estado = null)
    {
        var solicitudes = await _viajeRepositorio.ListadoSolicitudesDisponibles(estado);

        if (prestadorId > 0 && solicitudes.Count > 0)
        {
            var idsViajes = solicitudes.Select(s => s.Id).ToList();
            var ofertasDelPrestador = _context.OfertasViajes
                .Where(o => o.IdPrestador == prestadorId && o.EstadoOferta == "ACTIVA" && idsViajes.Contains(o.IdViaje))
                .ToList();

            foreach (var solicitud in solicitudes)
            {
                var oferta = ofertasDelPrestador.FirstOrDefault(o => o.IdViaje == solicitud.Id);
                if (oferta != null)
                {
                    solicitud.YaOferto = true;
                    solicitud.MontoOfertadoPorMi = oferta.MontoOfertado;
                }
            }
        }

        return Ok(solicitudes);
    }

    // GET: todos los viajes de la empresa
    [HttpGet("{prestadorId:int}/viajes")] // api/prestador/{prestadorId}/viajes
    public async Task<ActionResult<List<ViajePrestadorDTO>>> GetViajes(int prestadorId, string? estado = null)
    {
        var viajes = await _viajeRepositorio.ListadoPorPrestador(prestadorId, estado);
        return Ok(viajes);
    }

    // GET: detalle de un viaje de la empresa
    [HttpGet("{prestadorId:int}/viajes/{viajeId:int}")] // api/prestador/{prestadorId}/viajes/{viajeId}
    public async Task<ActionResult<ViajeDetalladoDTO>> GetViajeDetalle(int prestadorId, int viajeId)
    {
        var viaje = await _viajeRepositorio.ObtenerDetalle(viajeId, prestadorId, true);

        if (viaje == null)
        {
            return NotFound("Viaje no encontrado.");
        }

        return Ok(CrearDetalleDTO(viaje));
    }

    // POST: El prestador agrega un nuevo chofer a la empresa
    [HttpPost("choferes")] // api/prestador/choferes 
    public async Task<ActionResult<Chofer>> AltaChofer(ChoferAltaDTO dto)
    {
        var prestador = await _usuarioRepositorio.ObtenerPorId(dto.IdPrestador);
        if (prestador == null || prestador.Rol != "Prestador")
        {
            return NotFound("El prestador indicado no existe.");
        }

        var existeEmail = await _usuarioRepositorio.EmailExiste(dto.Email, 0);
        if (existeEmail)
        {
            return Conflict("El email ya está registrado.");
        }

        // Le pasamos el DTO directamente al repositorio
        var choferCreado = await _choferRepositorio.CrearChoferConUsuario(dto);

        return Ok(choferCreado);
    }

    // GET: Lista los choferes de un prestador
    [HttpGet("{prestadorId:int}/choferes")] // api/prestador/{prestadorId}/choferes
    public async Task<ActionResult<List<ChoferDTO>>> GetChoferes(int prestadorId)
    {
        var listaChoferes = await _choferRepositorio.ObtenerPorPrestador(prestadorId);

        var choferesDto = listaChoferes.Select(c => new ChoferDTO
        {
            Id = c.Id,
            Nombre = c.Nombre,
            Apellido = c.Apellido,
            Licencia = c.Licencia,
            Estado = c.Estado
        }).ToList();

        return Ok(choferesDto);
    }

    // GET: Información del prestador y vehículos
    [HttpGet("{id:int}/perfil-publico")] // api/prestador/{id}/perfil-publico
    public async Task<ActionResult<PrestadorPerfilPublicoDTO>> GetPerfilPublico(int id)
    {
        var prestador = await _usuarioRepositorio.ObtenerPorId(id);

        if (prestador == null
            || prestador.Rol != Roles.Prestador
            || prestador.Estado != EstadosPrestador.Aprobado)
        {
            return NotFound("No se encontró el prestador");
        }

        (double? promedio, int total) = await _calificacionRepositorio.ObtenerPromedioRecibido(id);

        var listaVehiculos = await _vehiculoRepositorio.ObtenerPorPrestador(id);

        var vehiculosDto = listaVehiculos.Select(v => new VehiculoDTO
        {
            Id = v.Id,
            Patente = v.Patente,
            Nombre = v.Nombre,
            Marca = v.Marca,
            Licencia = v.Licencia,
            Estado = v.Estado
        }).ToList();

        var perfilPublico = new PrestadorPerfilPublicoDTO
        {
            Id = prestador.Id,
            Nombre = prestador.Nombre,
            Apellido = prestador.Apellido,
            Email = prestador.Email,
            Telefono = prestador.Telefono,
            FechaRegistro = prestador.FechaRegistro,
            Estado = prestador.Estado,
            Rol = prestador.Rol,
            RazonSocial = prestador.RazonSocial,
            PromedioCalificacion = promedio ?? 0.0,
            TotalCalificaciones = total,
            Vehiculos = vehiculosDto
        };

        return Ok(perfilPublico);
    }

    // PUT: Responder a solicitud de viaje (crear oferta en subasta)
    [HttpPut("viajes/{id:int}/responder")]
    public async Task<IActionResult> ResponderSolicitud(int id, ResponderSolicitudDTO dto, [FromQuery] int idPrestador = 0)
    {
        var viaje = await _viajeRepositorio.ObtenerPorId(id);
        if (viaje == null)
        {
            return NotFound("No encontrado");
        }

        if (viaje.Estado != EstadosViaje.Buscando && viaje.Estado != EstadosViaje.Contraofertado)
        {
            return BadRequest("El viaje no se encuentra disponible para recibir ofertas");
        }

        int ofertasActivas = _context.OfertasViajes.Count(o => o.IdViaje == id && o.EstadoOferta == "ACTIVA");
        if (ofertasActivas >= 5)
        {
            return BadRequest("Ya se alcanzó el límite de 5 ofertas para este viaje");
        }

        if (dto.Accion == "ACEPTAR" || dto.Accion == "ACEPTAR_OFERTA" || dto.Accion == "OFERTAR" || dto.Accion == "POSTULAR")
        {
            var prestadorId = idPrestador;
            if (prestadorId <= 0 && viaje.IdUsuario > 0) prestadorId = viaje.IdUsuario;

            bool yaOferto = _context.OfertasViajes.Any(o => o.IdViaje == id && o.IdPrestador == prestadorId && o.EstadoOferta == "ACTIVA");
            if (yaOferto)
            {
                return BadRequest("Ya enviaste una oferta para esta solicitud.");
            }
            var oferta = new OfertaViaje
            {
                IdViaje = id,
                IdPrestador = prestadorId,
                IdChoferPropuesto = dto.IdChofer > 0 ? dto.IdChofer : null,
                IdVehiculoPropuesto = dto.IdVehiculo > 0 ? dto.IdVehiculo : null,
                MontoOfertado = dto.MontoEstimado > 0 ? dto.MontoEstimado : viaje.Monto,
                EsContraoferta = false,
                EstadoOferta = "ACTIVA",
                FechaOferta = DateTime.Now
            };
            await _context.OfertasViajes.AddAsync(oferta);
            await _context.SaveChangesAsync();

            var prestador = await _usuarioRepositorio.ObtenerPorId(prestadorId);
            var ofertaDto = new NuevaOfertaDTO
            {
                IdOferta = oferta.Id,
                IdViaje = oferta.IdViaje,
                IdPrestador = oferta.IdPrestador,
                NombrePrestador = prestador != null ? (prestador.RazonSocial ?? (prestador.Nombre + " " + prestador.Apellido)) : string.Empty,
                MontoOfertado = oferta.MontoOfertado,
                EsContraoferta = oferta.EsContraoferta,
                EstadoOferta = oferta.EstadoOferta,
                FechaOferta = oferta.FechaOferta,
                IdChoferPropuesto = oferta.IdChoferPropuesto
            };

            await _hubContext.Clients.Group($"viaje_{id}").SendAsync("NuevaOfertaRecibida", ofertaDto);
            if (viaje.IdPasajero > 0)
            {
                await _hubContext.Clients.Group($"pasajero_{viaje.IdPasajero}").SendAsync("NuevaOfertaRecibida", ofertaDto);
            }

            await _notificador.CrearYEmitirAsync(
                viaje.IdPasajero,
                "Nueva oferta recibida",
                $"Nueva oferta recibida para tu viaje #MR-{id}",
                "OFERTA",
                $"/viajes/{id}/propuestas");

            return Ok(new { mensaje = "Oferta registrada", idOferta = oferta.Id });
        }
        else if (dto.Accion == "RECHAZAR")
        {
            viaje.Estado = EstadosViaje.Rechazado;
            await _viajeRepositorio.Update(viaje);
            return Ok(viaje);
        }
        else
        {
            return BadRequest("Acción inválida. Debe ser 'ACEPTAR' o 'RECHAZAR'.");
        }
    }

    // PUT: Enviar contraoferta al pasajero (crear oferta en subasta)
    [HttpPut("viajes/{id:int}/contraofertar")]
    public async Task<IActionResult> ContraOfertar(int id, ContraOfertaDTO dto, [FromQuery] int idPrestador = 0)
    {
        var viaje = await _viajeRepositorio.ObtenerPorId(id);
        if (viaje == null)
        {
            return NotFound("No encontrado");
        }

        if (viaje.Estado != EstadosViaje.Buscando && viaje.Estado != EstadosViaje.Contraofertado)
        {
            return BadRequest("El viaje no permite contraofertas en este estado");
        }

        int ofertasActivas2 = _context.OfertasViajes.Count(o => o.IdViaje == id && o.EstadoOferta == "ACTIVA");
        if (ofertasActivas2 >= 5)
        {
            return BadRequest("Ya se alcanzó el límite de 5 ofertas para este viaje");
        }

        var prestadorId2 = idPrestador;
        if (prestadorId2 <= 0 && viaje.IdUsuario > 0) prestadorId2 = viaje.IdUsuario;

        bool yaOferto2 = _context.OfertasViajes.Any(o => o.IdViaje == id && o.IdPrestador == prestadorId2 && o.EstadoOferta == "ACTIVA");
        if (yaOferto2)
        {
            return BadRequest("Ya enviaste una oferta para esta solicitud.");
        }
        var oferta2 = new OfertaViaje
        {
            IdViaje = id,
            IdPrestador = prestadorId2,
            IdChoferPropuesto = dto.IdChofer > 0 ? dto.IdChofer : null,
            IdVehiculoPropuesto = dto.IdVehiculo > 0 ? dto.IdVehiculo : null,
            MontoOfertado = dto.NuevoMonto,
            EsContraoferta = true,
            EstadoOferta = "ACTIVA",
            FechaOferta = DateTime.Now
        };
        await _context.OfertasViajes.AddAsync(oferta2);
        viaje.Estado = EstadosViaje.Contraofertado;
        await _viajeRepositorio.Update(viaje);
        await _context.SaveChangesAsync();

        var prestador2 = await _usuarioRepositorio.ObtenerPorId(prestadorId2);
        var ofertaDto2 = new NuevaOfertaDTO
        {
            IdOferta = oferta2.Id,
            IdViaje = oferta2.IdViaje,
            IdPrestador = oferta2.IdPrestador,
            NombrePrestador = prestador2 != null ? (prestador2.RazonSocial ?? (prestador2.Nombre + " " + prestador2.Apellido)) : string.Empty,
            MontoOfertado = oferta2.MontoOfertado,
            EsContraoferta = oferta2.EsContraoferta,
            EstadoOferta = oferta2.EstadoOferta,
            FechaOferta = oferta2.FechaOferta,
            IdChoferPropuesto = oferta2.IdChoferPropuesto
        };

        await _hubContext.Clients.Group($"viaje_{id}").SendAsync("NuevaOfertaRecibida", ofertaDto2);
        if (viaje.IdPasajero > 0)
        {
            await _hubContext.Clients.Group($"pasajero_{viaje.IdPasajero}").SendAsync("NuevaOfertaRecibida", ofertaDto2);
        }
        await _notificador.CrearYEmitirAsync(
            viaje.IdPasajero,
            "Nueva oferta recibida",
            $"Nueva oferta recibida para tu viaje #MR-{id}",
            "OFERTA",
            $"/viajes/{id}/propuestas");

        return Ok(new { mensaje = "Contraoferta enviada al pasajero", idOferta = oferta2.Id });
    }
    

    // POST: Registrar un nuevo vehículo
    [HttpPost("vehiculo")] // api/prestador/vehiculo
    public async Task<ActionResult<Vehiculo>> Post(RegistroVehiculoDTO dto)
    {
        var entidad = new Vehiculo
        {
            Patente = dto.Patente,
            Nombre = dto.Nombre,
            Marca = dto.Marca,
            Licencia = dto.Licencia,
            Estado = dto.Estado,
            FechaFabricación = dto.FechaFabricación,
            NumeroConductor = dto.NumeroConductor,
            CaracteristicasConductor = dto.CaracteristicasConductor,
            TipoVehiculo = dto.TipoVehiculo,
            CapacidadCarga = dto.CapacidadCarga,
            MarcaModelo = dto.MarcaModelo,
            IdUsuario = dto.IdUsuario,
            IdChofer = dto.IdChofer > 0 ? dto.IdChofer : null
        };

        var vehiculoCreado = await _vehiculoRepositorio.Insert(entidad);
        return Ok(vehiculoCreado);
    }

    // PUT: Actualizar un vehículo existente (datos técnicos, estado y conductor asignado)
    [HttpPut("vehiculo/{id:int}")] // api/prestador/vehiculo/{id}
    public async Task<ActionResult<Vehiculo>> PutVehiculo(int id, [FromBody] RegistroVehiculoDTO dto)
    {
        var entidad = await _vehiculoRepositorio.ObtenerPorId(id);

        if (entidad == null)
        {
            return NotFound("Vehículo no encontrado.");
        }

        entidad.Patente = dto.Patente;
        entidad.Nombre = dto.Nombre;
        entidad.Marca = dto.Marca;
        entidad.MarcaModelo = dto.MarcaModelo;
        entidad.TipoVehiculo = dto.TipoVehiculo;
        entidad.CapacidadCarga = dto.CapacidadCarga;
        entidad.Licencia = dto.Licencia;
        entidad.Estado = dto.Estado;
        entidad.FechaFabricación = dto.FechaFabricación;
        entidad.NumeroConductor = dto.NumeroConductor;
        entidad.CaracteristicasConductor = dto.CaracteristicasConductor;
        entidad.IdChofer = dto.IdChofer > 0 ? dto.IdChofer : null;

        var actualizado = await _vehiculoRepositorio.Update(entidad);
        return Ok(actualizado);
    }

    // GET: Listado de vehículos de un prestador
    [HttpGet("{id:int}/vehiculos")]
    public async Task<ActionResult<List<VehiculoDTO>>> GetVehiculos(int id)
    {
        var listaVehiculos = await _vehiculoRepositorio.ObtenerPorPrestador(id);
        return Ok(listaVehiculos);
    }

    // PUT: Iniciar un viaje (api/prestador/viajes/{id}/iniciar)
    [HttpPut("viajes/{id:int}/iniciar")]
    public async Task<IActionResult> IniciarServicio(int id)
    {
        var viaje = await _viajeRepositorio.ObtenerPorId(id);

        if (viaje == null)
        {
            return NotFound("No encontrado");
        }

        // 1. REQUERIMIENTO: Verificar que el viaje tenga un chofer asignado
        if (viaje.IdChofer <= 0)
        {
            return BadRequest("No se puede iniciar el viaje porque aún no tiene un chofer asignado.");
        }

        // 2. Verificar que no esté iniciado o finalizado previamente
        if (viaje.Estado == EstadosViaje.EnTransito || viaje.Estado == EstadosViaje.Finalizado)
        {
            return BadRequest("El viaje ya fue iniciado o finalizado");
        }

        // Cambiar estado a EnTransito
        viaje.Estado = EstadosViaje.EnTransito;
        await _viajeRepositorio.Update(viaje);

        await NotificarEstadoAsync(viaje, EstadosViaje.EnTransito, "El viaje ha sido iniciado y está en curso");

        return Ok(new { mensaje = "Viaje iniciado correctamente" });
    }

    // PUT: Finalizar un viaje
    [HttpPut("viajes/{id:int}/finalizar")]
    public async Task<IActionResult> FinalizarServicio(int id)
    {
        var viaje = await _viajeRepositorio.ObtenerPorId(id);

        if (viaje == null)
        {
            return NotFound("No encontrado");
        }

        if (viaje.Estado != EstadosViaje.EnTransito) // Verifica que el viaje esté en tránsito antes de finalizarlo.
        {
            return BadRequest("El viaje no está en curso, no se puede finalizar");
        }

        await _viajeRepositorio.FinalizarViaje(viaje);

        await NotificarEstadoAsync(viaje, EstadosViaje.Finalizado, "Viaje finalizado correctamente");

        return Ok(new { mensaje = "Viaje finalizado correctamente" });
    }

    // PUT: Registrar pago de un viaje
    [HttpPut("viajes/{id:int}/registrar-pago")]
    public async Task<ActionResult> RegistrarPago(int id, ConfirmacionPagoDTO dto)
    {
        var viaje = await _viajeRepositorio.ObtenerPorId(id);

        if (viaje == null)
        {
            return NotFound("Viaje no encontrado");
        }

        viaje.EstadoPago = "PAGADO";
        viaje.Monto = dto.montoCobrado;
        viaje.MetodoDePago = dto.metodoPago;

        await _viajeRepositorio.Update(viaje);

        await NotificarEstadoAsync(viaje, viaje.Estado, "Pago registrado");

        return Ok(new { mensaje = "Pago realizado con exito", viaje });
    }

    // GET: Tarifa base por km configurada por el prestador
    [HttpGet("{id:int}/tarifa-km")]
    public async Task<ActionResult<TarifaKmDTO>> ObtenerTarifaKm(int id)
    {
        var prestador = await _usuarioRepositorio.ObtenerPorId(id);
        if (prestador == null || prestador.Rol != "Prestador")
        {
            return NotFound("Prestador no encontrado");
        }

        var tarifa = new TarifaKmDTO { TarifaBaseKm = prestador.TarifaBaseKm ?? 0m };
        return Ok(tarifa);
    }

    // PUT: Configurar tarifa por km del prestador (opción A)
    [HttpPut("{id:int}/tarifa-km")]
    public async Task<IActionResult> ConfigurarTarifaKm(int id, TarifaKmDTO dto)
    {
        var prestador = await _usuarioRepositorio.ObtenerPorId(id);
        if (prestador == null || prestador.Rol != "Prestador")
        {
            return NotFound("Prestador no encontrado");
        }

        if (dto.TarifaBaseKm < 0)
        {
            return BadRequest("La tarifa base por kilómetro no puede ser negativa");
        }

        prestador.TarifaBaseKm = dto.TarifaBaseKm;
        await _usuarioRepositorio.Update(prestador);
        return Ok(new { mensaje = "Tarifa por km actualizada", tarifaBaseKm = prestador.TarifaBaseKm });
    }

    // GET: Obtener un chofer por id
    [HttpGet("choferes/{choferId:int}")]
    public async Task<IActionResult> ObtenerChoferPorId(int choferId)
    {
        try
        {
            var chofer = await _choferRepositorio.ObtenerPorIdAsync(choferId);

            if (chofer == null)
            {
                return NotFound(new { mensaje = "El chofer solicitado no existe." });
            }

            return Ok(chofer);
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { mensaje = "Error interno del servidor", detalle = ex.Message });
        }
    }

    // PUT: Modificar datos de un chofer
    [HttpPut("choferes/{choferId:int}")]
    public async Task<IActionResult> ModificarChofer(int choferId, [FromBody] ChoferUpdateDto dto)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var actualizado = await _choferRepositorio.ActualizarChoferAsync(choferId, dto);

            if (!actualizado)
            {
                return NotFound(new { mensaje = "No se pudo actualizar. El chofer no existe." });
            }

            return Ok(new { mensaje = "Datos del chofer actualizados correctamente." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { mensaje = "Error al actualizar el chofer", detalle = ex.Message });
        }
    }

    // DELETE: Baja lógica de un chofer
    [HttpDelete("choferes/{choferId:int}")]
    public async Task<IActionResult> BajaChofer(int choferId)
    {
        try
        {
            var tieneViajesPendientes = await _choferRepositorio.TieneViajesEnTransitoAsync(choferId);

            if (tieneViajesPendientes)
            {
                return BadRequest(new { mensaje = "No se puede dar de baja. El chofer tiene viajes en tránsito asignados." });
            }

            var bajaExitosa = await _choferRepositorio.BajaLogicaAsync(choferId);

            if (!bajaExitosa)
            {
                return NotFound(new { mensaje = "No se pudo dar de baja. El chofer no existe o ya está inactivo." });
            }

            return Ok(new { mensaje = "Chofer dado de baja exitosamente." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { mensaje = "Error al intentar dar de baja al chofer", detalle = ex.Message });
        }
    }

    private async Task NotificarEstadoAsync(Viaje viaje, string estado, string mensaje)
    {
        var estadoDto = new EstadoViajeActualizadoDTO
        {
            IdViaje = viaje.Id,
            Estado = estado,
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

    private ViajeDetalladoDTO CrearDetalleDTO(Viaje viaje)
    {
        string normEstado = EstadosViaje.Normalizar(viaje.Estado);
        bool viajeConSeguimiento = normEstado == "asignado"
            || normEstado == "carga-subida"
            || normEstado == "en-transito"
            || normEstado == "llegada-destino";

        UbicacionChoferActualizadoDTO? ultimaUbicacion = viajeConSeguimiento
            ? _ubicacionStore.ObtenerMasReciente(viaje.Id, viaje.IdChofer, viaje.Chofer?.IdUsuario)
            : null;

        return new ViajeDetalladoDTO
        {
            Id = viaje.Id,
            Origen = viaje.Origen,
            Destino = viaje.Destino,
            TipoSolicitud = viaje.TipoSolicitud,
            Estado = viaje.Estado,
            EstadoPago = viaje.EstadoPago,
            Fecha = viaje.Fecha,
            Hora = viaje.Hora,
            FechaHoraReserva = viaje.FechaHoraReserva,
            Monto = viaje.Monto,
            MontoEstimado = viaje.MontoEstimado,
            MetodoDePago = viaje.MetodoDePago,
            EquipajeCarga = viaje.EquipajeCarga,
            DetalleCarga = viaje.DetalleCarga,
            MotivoCancelacion = viaje.MotivoCancelacion,
            IdPasajero = viaje.IdPasajero,
            NombrePasajero = viaje.Pasajero == null
                ? string.Empty
                : NombreCompleto(viaje.Pasajero.Nombre, viaje.Pasajero.Apellido),
            IdUsuario = viaje.IdUsuario,
            NombrePrestador = viaje.Usuario == null
                ? null
                : NombreCompleto(viaje.Usuario.Nombre, viaje.Usuario.Apellido, viaje.Usuario.RazonSocial),
            CalificadoPorPasajero = viaje.CalificadoPorPasajero,
            IdChofer = viaje.IdChofer > 0 ? viaje.IdChofer : null,
            NombreChofer = viaje.Chofer == null
                ? null
                : NombreCompleto(viaje.Chofer.Nombre, viaje.Chofer.Apellido),
            IdVehiculo = viaje.IdVehiculo > 0 ? viaje.IdVehiculo : null,
            Patente = viaje.Vehiculo?.Patente,
            Marca = viaje.Vehiculo?.Marca,
            LatitudActualChofer = ultimaUbicacion?.Latitud,
            LongitudActualChofer = ultimaUbicacion?.Longitud,
            UltimaActualizacionGps = ultimaUbicacion?.FechaHora
        };
    }

    private static string NombreCompleto(string? nombre, string? apellido, string? razonSocial = null)
    {
        if (!string.IsNullOrWhiteSpace(razonSocial))
        {
            return razonSocial.Trim();
        }

        return $"{nombre} {apellido}".Trim();
    }

    



}
