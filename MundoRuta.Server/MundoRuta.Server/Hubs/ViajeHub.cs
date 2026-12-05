using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MundoRuta.BD.Datos;
using MundoRuta.Server.Servicios;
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

            UbicacionChoferActualizadoDTO? ultima = _ubicacionStore.Obtener(viajeId);
            if (ultima is not null)
            {
                await Clients.Caller.SendAsync("UbicacionChoferActualizada", ultima);
            }
        }

        public async Task ReportarUbicacion(UbicacionGpsDTO dto)
        {
            if (dto is null || dto.IdViaje <= 0 || !_ubicacionStore.EsCoordenadaValida(dto.Latitud, dto.Longitud))
            {
                return;
            }

            UbicacionChoferActualizadoDTO evento = _ubicacionStore.Guardar(dto);

            if (!_ubicacionStore.TryObtenerParticipantes(dto.IdViaje, out int idPasajero, out int idPrestador))
            {
                var participantes = await _context.Viajes
                    .AsNoTracking()
                    .Where(v => v.Id == dto.IdViaje)
                    .Select(v => new { v.IdPasajero, v.IdUsuario })
                    .FirstOrDefaultAsync();

                if (participantes is not null)
                {
                    idPasajero = participantes.IdPasajero;
                    idPrestador = participantes.IdUsuario;
                    _ubicacionStore.GuardarParticipantes(dto.IdViaje, idPasajero, idPrestador);
                }
            }

            await Clients.Group($"viaje_{dto.IdViaje}").SendAsync("UbicacionChoferActualizada", evento);

            if (idPasajero > 0)
            {
                await Clients.Group($"pasajero_{idPasajero}").SendAsync("UbicacionChoferActualizada", evento);
            }

            if (idPrestador > 0)
            {
                await Clients.Group($"prestador_{idPrestador}").SendAsync("UbicacionChoferActualizada", evento);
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
