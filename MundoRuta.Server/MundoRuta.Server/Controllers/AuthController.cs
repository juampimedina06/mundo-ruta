using Microsoft.AspNetCore.Mvc;
using MundoRuta.BD.Datos.Entity;
using MundoRuta.Repositorio.Repositorios;
using MundoRuta.Shared;
using MundoRuta.Shared.DTO;

namespace MundoRuta.Server.Controllers
{
    [ApiController]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly IUsuarioRepositorio _usuarioRepositorio;
        private readonly IChoferRepositorio _choferRepositorio;

        public AuthController(IUsuarioRepositorio usuarioRepositorio, IChoferRepositorio choferRepositorio)
        {
            _usuarioRepositorio = usuarioRepositorio;
            _choferRepositorio = choferRepositorio;
        }

        [HttpPost("register")] // api/auth/register
        public async Task<ActionResult<int>> Register([FromBody] RegisterRequestDto registerDTO)
        {
            var existe = await _usuarioRepositorio.EmailExiste(registerDTO.Email);

            if (existe)
                return Conflict("El email ya está registrado.");

            var esPrestador = registerDTO.Rol == "Prestador";

            string? estadoAsignado = registerDTO.Rol switch
            {
                "Usuario" => "APROBADO",
                "Prestador" => "PENDIENTE",
                _ => null
            };

            if (estadoAsignado is null)
            {
                return BadRequest("Rol inválido. Solo se permite registrarse como Usuario o Prestador.");
            }

            var nuevoUsuario = new Usuario
            {
                Nombre = registerDTO.Nombre,
                Apellido = registerDTO.Apellido,
                Email = registerDTO.Email,
                Telefono = registerDTO.Telefono,
                Password = registerDTO.Password,
                FechaRegistro = DateTime.UtcNow,
                Rol = registerDTO.Rol,
                Estado = estadoAsignado,
                Cuit = esPrestador ? registerDTO.Cuit : "",
                RazonSocial = esPrestador ? registerDTO.RazonSocial : ""
            };

            var creado = await _usuarioRepositorio.Insert(nuevoUsuario);

            return Ok(creado.Id);
        }
        [HttpPost("login")] // api/auth/login
        public async Task<ActionResult> Login(LoginRequestDto loginDTO)
        {
            var usuario = await _usuarioRepositorio.ObtenerPorEmail(loginDTO.Email);

            if (usuario == null || usuario.Password != loginDTO.Password)
            {
                return Unauthorized("Credenciales incorrectas");
            }

            if (usuario.Estado == EstadosPrestador.Pendiente)
            {
                return StatusCode(403, "Cuenta pendiente de aprobación");
            }

            if (usuario.Rol == Roles.Chofer)
            {
                var chofer = await _choferRepositorio.ObtenerPorUsuario(usuario.Id);
                if (chofer != null)
                {
                    if (string.Equals(chofer.Estado, "INACTIVO", StringComparison.OrdinalIgnoreCase))
                    {
                        return StatusCode(403, "Cuenta inactiva o dada de baja");
                    }

                    if (string.Equals(usuario.Estado, "INACTIVO", StringComparison.OrdinalIgnoreCase))
                    {
                        usuario.Estado = "APROBADO";
                        await _usuarioRepositorio.Update(usuario);
                    }
                }
            }

            if (string.Equals(usuario.Estado, "INACTIVO", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, "Cuenta inactiva o dada de baja");
            }

            // Una empresa rechazada o suspendida tampoco puede iniciar sesión ni operar.
            if (usuario.Rol == Roles.Prestador
                && (usuario.Estado == EstadosPrestador.Rechazado || usuario.Estado == EstadosPrestador.Suspendido))
            {
                return StatusCode(403, "Cuenta rechazada o suspendida");
            }

            return Ok(new
            {
                mensaje = "Login exitoso",
                id = usuario.Id,
                nombre = usuario.Nombre,
                rol = usuario.Rol
            });
        }
    }
    
}