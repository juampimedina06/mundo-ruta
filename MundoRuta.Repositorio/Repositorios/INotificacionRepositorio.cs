using MundoRuta.BD.Datos.Entity;

namespace MundoRuta.Repositorio.Repositorios
{
    public interface INotificacionRepositorio
    {
        Task<Notificacion> CrearAsync(int usuarioId, string titulo, string mensaje);
        Task<bool> MarcarComoLeida(int id);
        Task<List<Notificacion>> ObtenerPorUsuario(int usuarioId);
    }
}