using MundoRuta.BD.Datos.Entity;

namespace MundoRuta.Repositorio.Repositorios
{
    public interface INotificacionRepositorio
    {
        Task<Notificacion> CrearAsync(int usuarioId, string titulo, string mensaje);
        Task<Notificacion?> CrearNotificacionViajeAsignado(int viajeId);
        Task<bool> MarcarComoLeida(int id);
        Task<List<Notificacion>> ObtenerPorPrestador(int prestadorId);
        Task<List<Notificacion>> ObtenerPorUsuario(int usuarioId);
        Task<int> ContarNoLeidas(int usuarioId);
        Task<bool> MarcarTodasComoLeidas(int usuarioId);
    }
}
