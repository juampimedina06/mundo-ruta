using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MundoRuta.BD.Datos;
using MundoRuta.Server.Servicios;
using MundoRuta.Shared;
using MundoRuta.Shared.DTO.Realtime;

namespace MundoRuta.Server.Hubs
{
    public class ViajeHub : Hub
    {
        private readonly IUbicacionViajeStore _ubicacionStore;
        private readonly AppDbContext _context;

        public ViajeHub(IUbicacionViajeStore ubicacionStore, AppDbContext context)
        {
            _ubicacionStore = ubicacionStore;
            _context = context;
        }

        public async Task UnirseAViaje(int viajeId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"viaje_{viajeId}");

            UbicacionChoferActualizadoDTO? ultima = null;

            if (viajeId > 0)
            {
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
            }

            if (ultima is not null)
            {
                await Clients.Caller.SendAsync("UbicacionChoferActualizada", ultima);
            }
        }

        public async Task ReportarUbicacion(UbicacionGpsDTO dto)
        {
            if (dto is null || !_ubicacionStore.EsCoordenadaValida(dto.Latitud, dto.Longitud))
            {
                return;
            }

            if (dto.IdViaje <= 0 && (!dto.IdChofer.HasValue || dto.IdChofer.Value <= 0))
            {
                return;
            }

            int? idChoferEntidad = null;
            int? idUsuarioChofer = null;

            if (dto.IdViaje > 0)
            {
                var viajeInfo = await _context.Viajes
                    .AsNoTracking()
                    .Include(v => v.Chofer)
                    .Where(v => v.Id == dto.IdViaje)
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
                    _ubicacionStore.GuardarParticipantes(dto.IdViaje, viajeInfo.IdPasajero, viajeInfo.IdUsuario);
                }
            }

            if (!idChoferEntidad.HasValue && dto.IdChofer.HasValue && dto.IdChofer.Value > 0)
            {
                int idBuscado = dto.IdChofer.Value;
                var choferInfo = await _context.Choferes
                    .AsNoTracking()
                    .Where(c => c.IdUsuario == idBuscado || c.Id == idBuscado)
                    .OrderByDescending(c => c.IdUsuario == idBuscado)
                    .Select(c => new { c.Id, c.IdUsuario })
                    .FirstOrDefaultAsync();

                if (choferInfo is not null)
                {
                    idChoferEntidad = choferInfo.Id;
                    idUsuarioChofer = choferInfo.IdUsuario;
                }
                else
                {
                    idChoferEntidad = idBuscado;
                }
            }

            UbicacionChoferActualizadoDTO eventoBase = _ubicacionStore.Guardar(dto, idChoferEntidad, idUsuarioChofer);

            // Difundimos la posición a todos los viajes activos del chofer (Asignado, Carga subida, En tránsito, Llegada a destino)
            // para que el pasajero lo vea de inmediato aunque el chofer esté en /chofer/home u otra pantalla.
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

                await Clients.Group($"viaje_{idViajeObjetivo}").SendAsync("UbicacionChoferActualizada", eventoViaje);

                if (idPasajeroObjetivo > 0)
                {
                    await Clients.Group($"pasajero_{idPasajeroObjetivo}").SendAsync("UbicacionChoferActualizada", eventoViaje);
                }

                if (idPrestadorObjetivo > 0)
                {
                    await Clients.Group($"prestador_{idPrestadorObjetivo}").SendAsync("UbicacionChoferActualizada", eventoViaje);
                }
            }
        }

        public async Task SalirDeViaje(int viajeId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"viaje_{viajeId}");
        }

        public async Task UnirseAPrestador(int idPrestador)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"prestador_{idPrestador}");
        }

        public async Task SalirDePrestador(int idPrestador)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"prestador_{idPrestador}");
        }

        public async Task UnirseAPasajero(int idPasajero)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"pasajero_{idPasajero}");
        }

        public async Task SalirDePasajero(int idPasajero)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"pasajero_{idPasajero}");
        }

        public async Task UnirseAChofer(int idChofer)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"chofer_{idChofer}");
        }

        public async Task SalirDeChofer(int idChofer)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"chofer_{idChofer}");
        }

        public async Task UnirseAChat(int idChat)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"chat_{idChat}");
        }

        public async Task SalirDeChat(int idChat)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"chat_{idChat}");
        }

        public async Task UnirseAPrestadoresDisponibles()
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "prestadores_disponibles");
        }

        public async Task SalirDePrestadoresDisponibles()
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, "prestadores_disponibles");
        }

        public async Task UnirseAUsuario(int idUsuario)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"usuario_{idUsuario}");
        }

        public async Task SalirDeUsuario(int idUsuario)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"usuario_{idUsuario}");
        }
    }
}
