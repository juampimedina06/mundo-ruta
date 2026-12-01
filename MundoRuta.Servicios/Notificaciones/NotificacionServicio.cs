using System.Collections.Generic;
using System.Threading.Tasks;
using MundoRuta.Servicios.ServiciosHTTP;
using MundoRuta.Shared.DTO;

namespace MundoRuta.Servicios.Notificaciones
{
    public sealed class NotificacionServicio : INotificacionServicio
    {
        private const string RutaBase = "api/notificaciones";
        private const string RutaPorUsuario = RutaBase + "/usuario/{0}";
        private const string RutaMarcarLeida = RutaBase + "/{0}/leida";
        private const string RutaMarcarTodas = RutaBase + "/usuario/{0}/leidas";

        private readonly IHttpServices _http;

        public NotificacionServicio(IHttpServices http)
        {
            _http = http;
        }

        public Task<HttpResp<List<NotificacionDTO>>> ObtenerPorUsuarioAsync(int usuarioId)
        {
            return _http.GetAsync<List<NotificacionDTO>>(string.Format(RutaPorUsuario, usuarioId));
        }

        public Task<HttpResp<object>> MarcarComoLeidaAsync(int id)
        {
            return _http.PutAsync(string.Format(RutaMarcarLeida, id));
        }

        public Task<HttpResp<object>> MarcarTodasComoLeidasAsync(int usuarioId)
        {
            return _http.PutAsync(string.Format(RutaMarcarTodas, usuarioId));
        }
    }
}