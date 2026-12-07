using Microsoft.Extensions.Logging;
using MundoRuta.Servicios.Realtime;
using MundoRuta.Servicios.Sesion;
using MundoRuta.Shared;

namespace MundoRuta.Server.Client.Infraestructura
{
    // Mantiene la membresía del grupo SignalR del rol activo sin acoplar el hub a la sesión.
    public sealed class GrupoRolHubCoordinador : IDisposable
    {
        private const string GrupoPasajero = "pasajero";
        private const string GrupoPrestador = "prestador";
        private const string GrupoChofer = "chofer";

        private readonly SesionEstado _sesion;
        private readonly IViajeHubService _hub;
        private readonly ILogger<GrupoRolHubCoordinador> _logger;
        private readonly SemaphoreSlim _sincronizacionLock = new SemaphoreSlim(1, 1);
        private string? _grupoActual;
        private int _idGrupoActual;
        private int _idUsuarioActual;
        private bool _disposed;

        public GrupoRolHubCoordinador(
            SesionEstado sesion,
            IViajeHubService hub,
            ILogger<GrupoRolHubCoordinador> logger)
        {
            _sesion = sesion;
            _hub = hub;
            _logger = logger;
            _sesion.CambioSesion += AlCambiarSesion;
            _hub.EstadoConexionCambiado += AlCambiarConexion;
        }

        public Task SincronizarAsync(CancellationToken cancellationToken = default)
        {
            return SincronizarInternoAsync(false, cancellationToken);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _sesion.CambioSesion -= AlCambiarSesion;
            _hub.EstadoConexionCambiado -= AlCambiarConexion;
            _sincronizacionLock.Dispose();
        }

        private async Task SincronizarInternoAsync(bool reconectado, CancellationToken cancellationToken)
        {
            if (_disposed)
            {
                return;
            }

            await _sincronizacionLock.WaitAsync(cancellationToken);
            try
            {
                // Tras una reconexión cambia el ConnectionId y el servidor ya no recuerda los grupos.
                if (reconectado)
                {
                    _grupoActual = null;
                    _idGrupoActual = 0;
                    _idUsuarioActual = 0;
                }

                await SincronizarGrupoRolAsync();
                await SincronizarGrupoUsuarioAsync();
            }
            finally
            {
                _sincronizacionLock.Release();
            }
        }

        private async Task SincronizarGrupoRolAsync()
        {
            string? grupoDeseado = ObtenerGrupoDeseado(out int idDeseado);
            if (string.Equals(grupoDeseado, _grupoActual, StringComparison.Ordinal) && idDeseado == _idGrupoActual)
            {
                return;
            }

            if (_grupoActual is not null)
            {
                await SalirDelGrupoAsync(_grupoActual, _idGrupoActual);
                _grupoActual = null;
                _idGrupoActual = 0;
            }

            if (grupoDeseado is null)
            {
                return;
            }

            if (await UnirseAlGrupoAsync(grupoDeseado, idDeseado))
            {
                _grupoActual = grupoDeseado;
                _idGrupoActual = idDeseado;
            }
        }

        // Grupo usuario_{id}: recibe "NuevaNotificacion" sin importar el rol (incluido Admin).
        private async Task SincronizarGrupoUsuarioAsync()
        {
            int idDeseado = _sesion.EstaLogueado ? _sesion.Id : 0;
            if (idDeseado == _idUsuarioActual)
            {
                return;
            }

            if (_idUsuarioActual != 0 && _hub.EstaConectado)
            {
                try
                {
                    await _hub.SalirDeUsuario(_idUsuarioActual);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "No se pudo salir del grupo usuario_{Id}.", _idUsuarioActual);
                }
            }
            _idUsuarioActual = 0;

            if (idDeseado == 0)
            {
                return;
            }

            try
            {
                await _hub.UnirseAUsuario(idDeseado);
                _idUsuarioActual = idDeseado;
                _logger.LogInformation("Unido al grupo usuario_{Id} del hub.", idDeseado);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo unir al grupo usuario_{Id}.", idDeseado);
            }
        }

        private string? ObtenerGrupoDeseado(out int id)
        {
            id = 0;
            if (!_sesion.EstaLogueado)
            {
                return null;
            }

            if (_sesion.TieneRol(Roles.Usuario))
            {
                id = _sesion.Id;
                return GrupoPasajero;
            }

            if (_sesion.TieneRol(Roles.Prestador))
            {
                id = _sesion.Id;
                return GrupoPrestador;
            }

            // Decisión del ticket: el chofer usa Usuario.Id, el único id que conoce el cliente.
            // El backend debe emitir "NuevaNotificacion" a chofer_{Usuario.Id}; los eventos actuales usan Chofer.Id.
            if (_sesion.TieneRol(Roles.Chofer))
            {
                id = _sesion.Id;
                return GrupoChofer;
            }

            return null; // Admin no se une a ningún grupo.
        }

        private async Task<bool> UnirseAlGrupoAsync(string grupo, int id)
        {
            try
            {
                switch (grupo)
                {
                    case GrupoPasajero:
                        await _hub.UnirseAPasajero(id);
                        break;
                    case GrupoPrestador:
                        await _hub.UnirseAPrestador(id);
                        break;
                    case GrupoChofer:
                        await _hub.UnirseAChofer(id);
                        break;
                    default:
                        return false;
                }

                _logger.LogInformation("Unido al grupo {Grupo}_{Id} del hub.", grupo, id);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo unir al grupo {Grupo}_{Id} del hub.", grupo, id);
                return false;
            }
        }

        private async Task SalirDelGrupoAsync(string grupo, int id)
        {
            // No abrimos una conexión nueva solo para salir de un grupo.
            if (!_hub.EstaConectado)
            {
                _logger.LogDebug("El hub no está conectado; se omite la salida de {Grupo}_{Id}.", grupo, id);
                return;
            }

            try
            {
                switch (grupo)
                {
                    case GrupoPasajero:
                        await _hub.SalirDePasajero(id);
                        break;
                    case GrupoPrestador:
                        await _hub.SalirDePrestador(id);
                        break;
                    case GrupoChofer:
                        await _hub.SalirDeChofer(id);
                        break;
                    default:
                        return;
                }

                _logger.LogInformation("Salido del grupo {Grupo}_{Id} del hub.", grupo, id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo salir del grupo {Grupo}_{Id} del hub.", grupo, id);
            }
        }

        private void AlCambiarSesion()
        {
            _ = EjecutarSeguroAsync(() => SincronizarAsync());
        }

        private void AlCambiarConexion(bool conectado)
        {
            if (!conectado)
            {
                return;
            }

            _ = EjecutarSeguroAsync(() => SincronizarInternoAsync(true, default));
        }

        private async Task EjecutarSeguroAsync(Func<Task> accion)
        {
            try
            {
                await accion();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo sincronizar el grupo del hub según la sesión.");
            }
        }
    }
}