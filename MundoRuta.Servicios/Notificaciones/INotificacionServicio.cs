using System.Collections.Generic;
using System.Threading.Tasks;
using MundoRuta.Servicios.ServiciosHTTP;
using MundoRuta.Shared.DTO;

namespace MundoRuta.Servicios.Notificaciones
{
    public interface INotificacionServicio
    {
        Task<HttpResp<List<NotificacionDTO>>> ObtenerPorUsuarioAsync(int usuarioId);

        Task<HttpResp<object>> MarcarComoLeidaAsync(int id);

        Task<HttpResp<object>> MarcarTodasComoLeidasAsync(int usuarioId);
    }
}