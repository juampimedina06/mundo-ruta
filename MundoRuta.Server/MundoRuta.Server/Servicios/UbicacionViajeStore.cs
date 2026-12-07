using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MundoRuta.Shared.DTO.Realtime;

namespace MundoRuta.Server.Servicios
{
    public interface IUbicacionViajeStore
    {
        bool EsCoordenadaValida(double latitud, double longitud);

        UbicacionChoferActualizadoDTO Guardar(UbicacionGpsDTO dto, int? idChoferEntidad = null, int? idUsuarioChofer = null);

        UbicacionChoferActualizadoDTO? Obtener(int idViaje);

        UbicacionChoferActualizadoDTO? ObtenerPorChofer(int? idChofer, int? idUsuarioChofer = null, int idViajeDestino = 0);

        UbicacionChoferActualizadoDTO? ObtenerMasReciente(int idViaje, int? idChofer, int? idUsuarioChofer = null);

        void GuardarParticipantes(int idViaje, int idPasajero, int idPrestador);

        bool TryObtenerParticipantes(int idViaje, out int idPasajero, out int idPrestador);
    }

    public sealed class UbicacionViajeStore : IUbicacionViajeStore
    {
        private sealed class CacheArchivoGps
        {
            public Dictionary<int, UbicacionChoferActualizadoDTO> PorChofer { get; set; } = new();
            public Dictionary<int, UbicacionChoferActualizadoDTO> PorUsuarioChofer { get; set; } = new();
        }

        private readonly ConcurrentDictionary<int, UbicacionChoferActualizadoDTO> _ultimasUbicaciones = new();
        private readonly ConcurrentDictionary<int, UbicacionChoferActualizadoDTO> _ultimasPorChofer = new();
        private readonly ConcurrentDictionary<int, UbicacionChoferActualizadoDTO> _ultimasPorUsuarioChofer = new();
        private readonly ConcurrentDictionary<int, (int IdPasajero, int IdPrestador)> _participantesPorViaje = new();
        private readonly object _archivoLock = new();
        private readonly string _rutaArchivoCache;

        public UbicacionViajeStore()
        {
            _rutaArchivoCache = Path.Combine(Path.GetTempPath(), "mundo-ruta-chofer-gps-cache.json");
            CargarDesdeDiscoSeguro();
        }

        public bool EsCoordenadaValida(double latitud, double longitud)
        {
            if (double.IsNaN(latitud) || double.IsInfinity(latitud) || double.IsNaN(longitud) || double.IsInfinity(longitud))
            {
                return false;
            }

            if (Math.Abs(latitud) > 90.0 || Math.Abs(longitud) > 180.0)
            {
                return false;
            }

            return !(latitud == 0.0 && longitud == 0.0);
        }

        public UbicacionChoferActualizadoDTO Guardar(UbicacionGpsDTO dto, int? idChoferEntidad = null, int? idUsuarioChofer = null)
        {
            int? choferEfectivo = idChoferEntidad.HasValue && idChoferEntidad.Value > 0
                ? idChoferEntidad
                : dto.IdChofer;

            UbicacionChoferActualizadoDTO evento = new UbicacionChoferActualizadoDTO
            {
                IdViaje = dto.IdViaje,
                IdChofer = choferEfectivo,
                Latitud = dto.Latitud,
                Longitud = dto.Longitud,
                Rumbo = dto.Rumbo,
                VelocidadKmh = dto.VelocidadKmh,
                PrecisionMetros = dto.PrecisionMetros,
                FechaHora = dto.FechaHora == default ? DateTime.Now : dto.FechaHora
            };

            if (dto.IdViaje > 0)
            {
                _ultimasUbicaciones[dto.IdViaje] = evento;
            }

            bool cambioChofer = false;
            if (choferEfectivo.HasValue && choferEfectivo.Value > 0)
            {
                _ultimasPorChofer[choferEfectivo.Value] = evento;
                cambioChofer = true;
            }

            if (idUsuarioChofer.HasValue && idUsuarioChofer.Value > 0)
            {
                _ultimasPorUsuarioChofer[idUsuarioChofer.Value] = evento;
                cambioChofer = true;
            }

            if (cambioChofer && !dto.EsSimulada)
            {
                GuardarEnDiscoSeguro();
            }

            return evento;
        }

        public UbicacionChoferActualizadoDTO? Obtener(int idViaje)
        {
            if (idViaje <= 0)
            {
                return null;
            }

            return _ultimasUbicaciones.TryGetValue(idViaje, out UbicacionChoferActualizadoDTO? ubicacion)
                ? ubicacion
                : null;
        }

        public UbicacionChoferActualizadoDTO? ObtenerPorChofer(int? idChofer, int? idUsuarioChofer = null, int idViajeDestino = 0)
        {
            UbicacionChoferActualizadoDTO? encontrada = null;

            if (idChofer.HasValue && idChofer.Value > 0
                && _ultimasPorChofer.TryGetValue(idChofer.Value, out UbicacionChoferActualizadoDTO? porChofer))
            {
                encontrada = porChofer;
            }

            if (idUsuarioChofer.HasValue && idUsuarioChofer.Value > 0
                && _ultimasPorUsuarioChofer.TryGetValue(idUsuarioChofer.Value, out UbicacionChoferActualizadoDTO? porUsuario)
                && (encontrada is null || porUsuario.FechaHora > encontrada.FechaHora))
            {
                encontrada = porUsuario;
            }

            if (encontrada is null
                && idChofer.HasValue && idChofer.Value > 0
                && _ultimasPorUsuarioChofer.TryGetValue(idChofer.Value, out UbicacionChoferActualizadoDTO? porUsuarioAlt))
            {
                encontrada = porUsuarioAlt;
            }

            if (encontrada is null)
            {
                return null;
            }

            if (idViajeDestino > 0)
            {
                UbicacionChoferActualizadoDTO clon = ClonarParaViaje(encontrada, idViajeDestino, idChofer);
                _ultimasUbicaciones[idViajeDestino] = clon;
                return clon;
            }

            return encontrada;
        }

        public UbicacionChoferActualizadoDTO? ObtenerMasReciente(int idViaje, int? idChofer, int? idUsuarioChofer = null)
        {
            UbicacionChoferActualizadoDTO? porViaje = Obtener(idViaje);
            UbicacionChoferActualizadoDTO? porChofer = ObtenerPorChofer(idChofer, idUsuarioChofer, idViajeDestino: 0);

            if (porViaje is null && porChofer is null)
            {
                return null;
            }

            if (porViaje is null)
            {
                UbicacionChoferActualizadoDTO clon = ClonarParaViaje(porChofer!, idViaje, idChofer);
                if (idViaje > 0)
                {
                    _ultimasUbicaciones[idViaje] = clon;
                }
                return clon;
            }

            if (porChofer is not null && porChofer.FechaHora > porViaje.FechaHora)
            {
                UbicacionChoferActualizadoDTO clon = ClonarParaViaje(porChofer, idViaje, idChofer);
                if (idViaje > 0)
                {
                    _ultimasUbicaciones[idViaje] = clon;
                }
                return clon;
            }

            return porViaje;
        }

        public void GuardarParticipantes(int idViaje, int idPasajero, int idPrestador)
        {
            if (idViaje <= 0)
            {
                return;
            }

            _participantesPorViaje[idViaje] = (idPasajero, idPrestador);
        }

        public bool TryObtenerParticipantes(int idViaje, out int idPasajero, out int idPrestador)
        {
            if (_participantesPorViaje.TryGetValue(idViaje, out (int IdPasajero, int IdPrestador) datos))
            {
                idPasajero = datos.IdPasajero;
                idPrestador = datos.IdPrestador;
                return true;
            }

            idPasajero = 0;
            idPrestador = 0;
            return false;
        }

        private static UbicacionChoferActualizadoDTO ClonarParaViaje(
            UbicacionChoferActualizadoDTO origen,
            int idViajeDestino,
            int? idChofer)
        {
            return new UbicacionChoferActualizadoDTO
            {
                IdViaje = idViajeDestino,
                IdChofer = idChofer ?? origen.IdChofer,
                Latitud = origen.Latitud,
                Longitud = origen.Longitud,
                Rumbo = origen.Rumbo,
                VelocidadKmh = origen.VelocidadKmh,
                PrecisionMetros = origen.PrecisionMetros,
                FechaHora = origen.FechaHora
            };
        }

        private void CargarDesdeDiscoSeguro()
        {
            try
            {
                if (!File.Exists(_rutaArchivoCache))
                {
                    return;
                }

                string json = File.ReadAllText(_rutaArchivoCache);
                CacheArchivoGps? cache = JsonSerializer.Deserialize<CacheArchivoGps>(json);
                if (cache is null)
                {
                    return;
                }

                foreach (KeyValuePair<int, UbicacionChoferActualizadoDTO> item in cache.PorChofer)
                {
                    if (item.Key > 0 && item.Value is not null && EsCoordenadaValida(item.Value.Latitud, item.Value.Longitud))
                    {
                        _ultimasPorChofer[item.Key] = item.Value;
                    }
                }

                foreach (KeyValuePair<int, UbicacionChoferActualizadoDTO> item in cache.PorUsuarioChofer)
                {
                    if (item.Key > 0 && item.Value is not null && EsCoordenadaValida(item.Value.Latitud, item.Value.Longitud))
                    {
                        _ultimasPorUsuarioChofer[item.Key] = item.Value;
                    }
                }
            }
            catch
            {
                // Si el cache temporal no se puede leer, arrancamos limpio en memoria.
            }
        }

        private void GuardarEnDiscoSeguro()
        {
            lock (_archivoLock)
            {
                try
                {
                    CacheArchivoGps cache = new CacheArchivoGps
                    {
                        PorChofer = new Dictionary<int, UbicacionChoferActualizadoDTO>(_ultimasPorChofer),
                        PorUsuarioChofer = new Dictionary<int, UbicacionChoferActualizadoDTO>(_ultimasPorUsuarioChofer)
                    };

                    string json = JsonSerializer.Serialize(cache);
                    File.WriteAllText(_rutaArchivoCache, json);
                }
                catch
                {
                    // Persistencia best-effort para sobrevivir reinicios locales del servidor.
                }
            }
        }
    }
}
