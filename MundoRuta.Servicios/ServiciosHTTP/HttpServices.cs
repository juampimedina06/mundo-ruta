using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace MundoRuta.Servicios.ServiciosHTTP
{
    public class HttpServices : IHttpServices
    {
        private static readonly JsonSerializerOptions OpcionesJsonWeb = new(JsonSerializerDefaults.Web);
        private readonly HttpClient http;

        public HttpServices(HttpClient http)
        {
            this.http = http;
        }

        public async Task<HttpResp<T>> GetAsync<T>(string url)
        {
            try
            {
                HttpResponseMessage response = await http.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    return new HttpResp<T>(default, true, response, null);
                }

                if (response.StatusCode == System.Net.HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
                {
                    return new HttpResp<T>(default, false, response, null);
                }

                T? dato = await response.Content.ReadFromJsonAsync<T>();
                return new HttpResp<T>(dato, false, response, null);
            }
            catch (Exception e)
            {
                return new HttpResp<T>(default, true, null, MensajeDeError("GET", url, e));
            }
        }

        public async Task<HttpResp<TResponse>> PostAsync<TRequest, TResponse>(string url, TRequest request)
        {
            try
            {
                HttpResponseMessage response = await http.PostAsJsonAsync(url, request);
                if (!response.IsSuccessStatusCode)
                {
                    return new HttpResp<TResponse>(default, true, response, null);
                }

                TResponse? dato = await response.Content.ReadFromJsonAsync<TResponse>();
                return new HttpResp<TResponse>(dato, false, response, null);
            }
            catch (Exception e)
            {
                return new HttpResp<TResponse>(default, true, null, MensajeDeError("POST", url, e));
            }
        }

        public async Task<HttpResp<TResponse>> PostAsync<TResponse>(string url)
        {
            try
            {
                HttpResponseMessage response = await http.PostAsync(url, null);
                if (!response.IsSuccessStatusCode)
                {
                    return new HttpResp<TResponse>(default, true, response, null);
                }

                TResponse? dato = await response.Content.ReadFromJsonAsync<TResponse>();
                return new HttpResp<TResponse>(dato, false, response, null);
            }
            catch (Exception e)
            {
                return new HttpResp<TResponse>(default, true, null, MensajeDeError("POST", url, e));
            }
        }

        public async Task<HttpResp<object>> PostAsync<TRequest>(string url, TRequest request)
        {
            try
            {
                HttpResponseMessage response = await http.PostAsJsonAsync(url, request);
                if (!response.IsSuccessStatusCode)
                {
                    return new HttpResp<object>(default, true, response, null);
                }

                return new HttpResp<object>(null, false, response, null);
            }
            catch (Exception e)
            {
                return new HttpResp<object>(default, true, null, MensajeDeError("POST", url, e));
            }
        }

        public async Task<HttpResp<TResponse>> PutAsync<TRequest, TResponse>(string url, TRequest request)
        {
            try
            {
                using StringContent contenido = new(JsonSerializer.Serialize(request, OpcionesJsonWeb), Encoding.UTF8, "application/json");
                HttpResponseMessage response = await http.PutAsync(url, contenido);
                if (!response.IsSuccessStatusCode)
                {
                    return new HttpResp<TResponse>(default, true, response, null);
                }

                TResponse? dato = await response.Content.ReadFromJsonAsync<TResponse>();
                return new HttpResp<TResponse>(dato, false, response, null);
            }
            catch (Exception e)
            {
                return new HttpResp<TResponse>(default, true, null, MensajeDeError("PUT", url, e));
            }
        }

        public async Task<HttpResp<TResponse>> PutAsync<TResponse>(string url)
        {
            try
            {
                HttpResponseMessage response = await http.PutAsync(url, null);
                if (!response.IsSuccessStatusCode)
                {
                    return new HttpResp<TResponse>(default, true, response, null);
                }

                TResponse? dato = await response.Content.ReadFromJsonAsync<TResponse>();
                return new HttpResp<TResponse>(dato, false, response, null);
            }
            catch (Exception e)
            {
                return new HttpResp<TResponse>(default, true, null, MensajeDeError("PUT", url, e));
            }
        }

        public async Task<HttpResp<object>> PutAsync<TRequest>(string url, TRequest request)
        {
            try
            {
                using StringContent contenido = new(JsonSerializer.Serialize(request, OpcionesJsonWeb), Encoding.UTF8, "application/json");
                HttpResponseMessage response = await http.PutAsync(url, contenido);
                if (!response.IsSuccessStatusCode)
                {
                    return new HttpResp<object>(default, true, response, null);
                }

                return new HttpResp<object>(null, false, response, null);
            }
            catch (Exception e)
            {
                return new HttpResp<object>(default, true, null, MensajeDeError("PUT", url, e));
            }
        }

        public async Task<HttpResp<object>> PutAsync(string url)
        {
            try
            {
                HttpResponseMessage response = await http.PutAsync(url, null);
                if (!response.IsSuccessStatusCode)
                {
                    return new HttpResp<object>(default, true, response, null);
                }

                return new HttpResp<object>(null, false, response, null);
            }
            catch (Exception e)
            {
                return new HttpResp<object>(default, true, null, MensajeDeError("PUT", url, e));
            }
        }

        public async Task<HttpResp<TResponse>> DeleteAsync<TResponse>(string url)
        {
            try
            {
                HttpResponseMessage response = await http.DeleteAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    return new HttpResp<TResponse>(default, true, response, null);
                }

                if (response.Content.Headers.ContentLength is null or 0)
                {
                    return new HttpResp<TResponse>(default, false, response, null);
                }

                TResponse? dato = await response.Content.ReadFromJsonAsync<TResponse>();
                return new HttpResp<TResponse>(dato, false, response, null);
            }
            catch (Exception e)
            {
                return new HttpResp<TResponse>(default, true, null, MensajeDeError("DELETE", url, e));
            }
        }

        public async Task<HttpResp<object>> DeleteAsync(string url)
        {
            try
            {
                HttpResponseMessage response = await http.DeleteAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    return new HttpResp<object>(default, true, response, null);
                }

                return new HttpResp<object>(null, false, response, null);
            }
            catch (Exception e)
            {
                return new HttpResp<object>(default, true, null, MensajeDeError("DELETE", url, e));
            }
        }

        private static string MensajeDeError(string metodo, string url, Exception e)
        {
            string detalle = $"{metodo} {url} ({e.GetType().Name}): {e.Message}";
            Console.Error.WriteLine("[HttpServices] " + detalle);
            return "No se pudo completar la solicitud. Detalle: " + detalle;
        }
    }
}
