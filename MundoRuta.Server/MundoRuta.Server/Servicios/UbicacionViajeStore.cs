using System;
using System.Collections.Concurrent;
using MundoRuta.Shared.DTO.Realtime;

namespace MundoRuta.Server.Servicios
{
    public interface IUbicacionViajeStore
    {
        bool EsCoordenadaValida(double latitud, double longitud);

        UbicacionChoferActualizadoDTO Guardar(UbicacionGpsDTO dto);

        UbicacionChoferActualizadoDTO? Obtener(int idViaje);

        void GuardarParticipantes(int idViaje, int idPasajero, int idPrestador);

        bool TryObtenerParticipantes(int idViaje, out int idPasajero, out int idPrestador);
    }

    public sealed class UbicacionViajeStore : IUbicacionViajeStore
    {
        private readonly ConcurrentDictionary<int, UbicacionChoferActualizadoDTO> _ultimasUbicaciones = new();
        private readonly ConcurrentDictionary<int, (int IdPasajero, int IdPrestador)> _participantesPorViaje = new();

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

        public UbicacionChoferActualizadoDTO Guardar(UbicacionGpsDTO dto)
        {
            UbicacionChoferActualizadoDTO evento = new UbicacionChoferActualizadoDTO
            {
                IdViaje = dto.IdViaje,
                IdChofer = dto.IdChofer,
                Latitud = dto.Latitud,
                Longitud = dto.Longitud,
                Rumbo = dto.Rumbo,
                VelocidadKmh = dto.VelocidadKmh,
                PrecisionMetros = dto.PrecisionMetros,
                FechaHora = dto.FechaHora == default ? DateTime.Now : dto.FechaHora
            };

            _ultimasUbicaciones[dto.IdViaje] = evento;
            return evento;
        }

        public UbicacionChoferActualizadoDTO? Obtener(int idViaje)
        {
            return _ultimasUbicaciones.TryGetValue(idViaje, out UbicacionChoferActualizadoDTO? ubicacion)
                ? ubicacion
                : null;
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
    }
}
