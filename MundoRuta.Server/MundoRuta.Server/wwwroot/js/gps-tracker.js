(function () {
    "use strict";

    const sesiones = new Map();
    const CACHE_GPS_KEY = "mr_ultimo_gps_real";
    const CACHE_GPS_TTL_MS = 15 * 60 * 1000;

    function guardarGpsEnCache(lectura) {
        try {
            if (!lectura || lectura.esSimulada || !esCoordenadaValida(lectura.latitud, lectura.longitud)) {
                return;
            }
            localStorage.setItem(CACHE_GPS_KEY, JSON.stringify({
                latitud: lectura.latitud,
                longitud: lectura.longitud,
                precisionMetros: lectura.precisionMetros,
                ts: Date.now()
            }));
        } catch (err) {
        }
    }

    function leerGpsEnCache() {
        try {
            const raw = localStorage.getItem(CACHE_GPS_KEY);
            if (!raw) {
                return null;
            }
            const data = JSON.parse(raw);
            if (!data || !esCoordenadaValida(data.latitud, data.longitud)) {
                return null;
            }
            if (!data.ts || (Date.now() - data.ts) > CACHE_GPS_TTL_MS) {
                return null;
            }
            return {
                latitud: data.latitud,
                longitud: data.longitud,
                rumbo: null,
                velocidad: null,
                precisionMetros: data.precisionMetros || null,
                esSimulada: false
            };
        } catch (err) {
            return null;
        }
    }

    function esNumeroFinito(valor) {
        return typeof valor === "number" && Number.isFinite(valor);
    }

    function esCoordenadaValida(lat, lng) {
        return esNumeroFinito(lat)
            && esNumeroFinito(lng)
            && Math.abs(lat) <= 90
            && Math.abs(lng) <= 180
            && !(lat === 0 && lng === 0);
    }

    function calcularRumboGrados(lat1, lon1, lat2, lon2) {
        const rad = Math.PI / 180;
        const phi1 = lat1 * rad;
        const phi2 = lat2 * rad;
        const deltaLon = (lon2 - lon1) * rad;

        const y = Math.sin(deltaLon) * Math.cos(phi2);
        const x = Math.cos(phi1) * Math.sin(phi2)
            - Math.sin(phi1) * Math.cos(phi2) * Math.cos(deltaLon);

        const rumbo = (Math.atan2(y, x) * 180 / Math.PI + 360) % 360;
        return Number.isFinite(rumbo) ? Math.round(rumbo * 10) / 10 : null;
    }

    function distanciaAproxMetros(lat1, lon1, lat2, lon2) {
        const rad = Math.PI / 180;
        const dLat = (lat2 - lat1) * rad;
        const dLon = (lon2 - lon1) * rad;
        const a = Math.sin(dLat / 2) * Math.sin(dLat / 2)
            + Math.cos(lat1 * rad) * Math.cos(lat2 * rad)
            * Math.sin(dLon / 2) * Math.sin(dLon / 2);
        const c = 2 * Math.atan2(Math.sqrt(a), Math.sqrt(Math.max(0, 1 - a)));
        return 6371000 * c;
    }

    function obtenerOCrearSesion(clave) {
        let sesion = sesiones.get(clave);
        if (!sesion) {
            sesion = {
                watchId: null,
                heartbeatId: null,
                simulacionId: null,
                dotNetRef: null,
                ultimaLectura: null,
                ultimoEnvioMs: 0,
                pasoSimulacion: 0
            };
            sesiones.set(clave, sesion);
        }
        return sesion;
    }

    function detenerWatchReal(sesion) {
        if (sesion.watchId !== null && navigator.geolocation) {
            try {
                navigator.geolocation.clearWatch(sesion.watchId);
            } catch (err) {
                // Ignorar si el navegador ya limpió el watcher.
            }
            sesion.watchId = null;
        }

        if (sesion.heartbeatId !== null) {
            clearInterval(sesion.heartbeatId);
            sesion.heartbeatId = null;
        }
    }

    function detenerSimulacionInterna(sesion) {
        if (sesion.simulacionId !== null) {
            clearInterval(sesion.simulacionId);
            sesion.simulacionId = null;
        }
    }

    function emitirLectura(sesion, lectura) {
        if (!sesion.dotNetRef) {
            return;
        }

        sesion.ultimoEnvioMs = Date.now();
        sesion.dotNetRef.invokeMethodAsync(
            "NotificarLecturaGps",
            lectura.latitud,
            lectura.longitud,
            lectura.rumbo,
            lectura.velocidad,
            lectura.precisionMetros,
            lectura.esSimulada
        ).catch(function () {
            // El componente Blazor pudo haberse desmontado.
        });
    }

    window.gpsTracker = {
        /**
         * Inicia la captura real con navigator.geolocation.watchPosition.
         * Emite ante cambio de posición (con throttle mínimo) o cada intervaloMs (3000-5000 ms).
         */
        iniciar: function (clave, dotNetRef, intervaloMs) {
            const sesion = obtenerOCrearSesion(clave);
            detenerWatchReal(sesion);
            detenerSimulacionInterna(sesion);
            sesion.dotNetRef = dotNetRef || null;

            const periodo = esNumeroFinito(intervaloMs) && intervaloMs >= 3000 && intervaloMs <= 5000
                ? intervaloMs
                : 4000;

            if (!navigator.geolocation) {
                if (sesion.dotNetRef) {
                    sesion.dotNetRef.invokeMethodAsync(
                        "NotificarEstadoErrorGps",
                        "NO_SOPORTADO",
                        "El navegador no soporta geolocalización."
                    ).catch(function () { });
                }
                return false;
            }

            function procesarPosicion(pos) {
                if (!sesiones.has(clave)) {
                    return;
                }

                const coords = pos.coords;
                if (!esCoordenadaValida(coords.latitude, coords.longitude)) {
                    return;
                }

                let rumbo = esNumeroFinito(coords.heading) && coords.heading >= 0
                    ? Math.round(coords.heading * 10) / 10
                    : null;

                const velocidad = esNumeroFinito(coords.speed) && coords.speed >= 0
                    ? Math.round(coords.speed * 3.6 * 10) / 10
                    : null;

                const precision = esNumeroFinito(coords.accuracy) && coords.accuracy >= 0
                    ? Math.round(coords.accuracy)
                    : null;

                const anterior = sesion.ultimaLectura;
                let cambioSignificativo = true;

                if (anterior) {
                    const desplazamiento = distanciaAproxMetros(
                        anterior.latitud,
                        anterior.longitud,
                        coords.latitude,
                        coords.longitude);

                    if (rumbo === null && desplazamiento >= 3) {
                        rumbo = calcularRumboGrados(
                            anterior.latitud,
                            anterior.longitud,
                            coords.latitude,
                            coords.longitude);
                    }

                    cambioSignificativo = desplazamiento >= 5;
                }

                const lectura = {
                    latitud: coords.latitude,
                    longitud: coords.longitude,
                    rumbo: rumbo,
                    velocidad: velocidad,
                    precisionMetros: precision,
                    esSimulada: false
                };

                sesion.ultimaLectura = lectura;
                guardarGpsEnCache(lectura);

                const transcurrido = Date.now() - sesion.ultimoEnvioMs;
                if (!anterior || (cambioSignificativo && transcurrido >= 1500) || transcurrido >= periodo) {
                    emitirLectura(sesion, lectura);
                }
            }

            function iniciarWatch(altaPrecision) {
                if (!sesiones.has(clave)) {
                    return;
                }

                if (sesion.watchId !== null) {
                    try {
                        navigator.geolocation.clearWatch(sesion.watchId);
                    } catch (err) {
                    }
                    sesion.watchId = null;
                }

                sesion.watchId = navigator.geolocation.watchPosition(
                    procesarPosicion,
                    function (err) {
                        if (!sesiones.has(clave)) {
                            return;
                        }

                        // En PCs/notebooks sin chip GPS, enableHighAccuracy:true suele fallar con code 2 o 3;
                        // degradamos automáticamente a geolocalización por red/Wi-Fi.
                        if (altaPrecision && err && (err.code === 2 || err.code === 3)) {
                            iniciarWatch(false);
                            return;
                        }

                        if (!sesion.dotNetRef) {
                            return;
                        }

                        let codigo = "NO_DISPONIBLE";
                        let mensaje = "No se pudo obtener la señal GPS del dispositivo.";

                        if (err && err.code === 1) {
                            codigo = "PERMISO_DENEGADO";
                            mensaje = "Permiso GPS requerido";
                        } else if (err && err.code === 3) {
                            codigo = "TIMEOUT";
                            mensaje = "Tiempo de espera agotado al obtener señal GPS.";
                        }

                        sesion.dotNetRef.invokeMethodAsync("NotificarEstadoErrorGps", codigo, mensaje)
                            .catch(function () { });
                    },
                    altaPrecision
                        ? { enableHighAccuracy: true, maximumAge: 5000, timeout: 12000 }
                        : { enableHighAccuracy: false, maximumAge: 15000, timeout: 20000 }
                );
            }

            // Si ya obtuvimos una lectura real reciente en este dispositivo (ej. desde /chofer/home),
            // la emitimos al instante para evitar demoras al cambiar de pantalla.
            const lecturaReciente = leerGpsEnCache();
            if (lecturaReciente) {
                sesion.ultimaLectura = lecturaReciente;
                emitirLectura(sesion, lecturaReciente);
            }

            // Solicitud rápida inicial por red/Wi-Fi para tener señal inmediata en escritorio.
            try {
                navigator.geolocation.getCurrentPosition(
                    procesarPosicion,
                    function () { },
                    { enableHighAccuracy: false, maximumAge: 60000, timeout: 10000 }
                );
            } catch (err) {
            }

            iniciarWatch(true);

            // Envío periódico cada 3-5 segundos incluso si el dispositivo permanece detenido.
            sesion.heartbeatId = setInterval(function () {
                if (!sesiones.has(clave)) {
                    clearInterval(sesion.heartbeatId);
                    return;
                }

                if (sesion.ultimaLectura && !sesion.ultimaLectura.esSimulada) {
                    const transcurrido = Date.now() - sesion.ultimoEnvioMs;
                    if (transcurrido >= periodo - 250) {
                        emitirLectura(sesion, sesion.ultimaLectura);
                    }
                }
            }, periodo);

            return true;
        },

        /**
         * Modo Simulación / Fallback en ruta (sigue las calles reales vía OSRM con respaldo interpolado).
         */
        iniciarSimulacion: function (clave, latOrigen, lonOrigen, latDestino, lonDestino, intervaloMs, dotNetRef) {
            const sesion = obtenerOCrearSesion(clave);
            detenerWatchReal(sesion);
            detenerSimulacionInterna(sesion);
            sesion.dotNetRef = dotNetRef || sesion.dotNetRef;

            const inicioLat = esCoordenadaValida(latOrigen, lonOrigen) ? latOrigen : -31.40940;
            const inicioLon = esCoordenadaValida(latOrigen, lonOrigen) ? lonOrigen : -64.20160;
            const finLat = esCoordenadaValida(latDestino, lonDestino) ? latDestino : -31.36720;
            const finLon = esCoordenadaValida(latDestino, lonDestino) ? lonDestino : -64.23610;

            const periodo = esNumeroFinito(intervaloMs) && intervaloMs >= 1000 && intervaloMs <= 5000
                ? intervaloMs
                : 3500;

            const totalPasos = 28;
            if (sesion.pasoSimulacion >= totalPasos) {
                sesion.pasoSimulacion = 0;
            }

            let prevLat = null;
            let prevLon = null;
            let rutaVialSimulada = null;

            function muestrearRutaVial(coordsGeoJson, pasos) {
                const puntos = [];
                for (let i = 0; i < coordsGeoJson.length; i++) {
                    const lng = coordsGeoJson[i][0];
                    const lat = coordsGeoJson[i][1];
                    if (esCoordenadaValida(lat, lng)) {
                        puntos.push([lat, lng]);
                    }
                }
                if (puntos.length < 2) {
                    return null;
                }

                const muestreados = [];
                for (let p = 0; p <= pasos; p++) {
                    const idx = Math.min(Math.round((p / pasos) * (puntos.length - 1)), puntos.length - 1);
                    muestreados.push(puntos[idx]);
                }
                return muestreados;
            }

            function ejecutarPaso() {
                if (!sesiones.has(clave)) {
                    detenerSimulacionInterna(sesion);
                    return;
                }

                let latActual;
                let lonActual;

                if (rutaVialSimulada && rutaVialSimulada.length > sesion.pasoSimulacion) {
                    latActual = rutaVialSimulada[sesion.pasoSimulacion][0];
                    lonActual = rutaVialSimulada[sesion.pasoSimulacion][1];
                } else {
                    const fraccion = Math.min(sesion.pasoSimulacion / totalPasos, 1);
                    const desvioCurva = Math.sin(fraccion * Math.PI) * 0.0025;
                    latActual = inicioLat + (finLat - inicioLat) * fraccion + desvioCurva;
                    lonActual = inicioLon + (finLon - inicioLon) * fraccion - (desvioCurva * 0.6);
                }

                let rumbo = null;
                if (prevLat !== null && prevLon !== null) {
                    rumbo = calcularRumboGrados(prevLat, prevLon, latActual, lonActual);
                } else {
                    rumbo = calcularRumboGrados(inicioLat, inicioLon, finLat, finLon);
                }

                prevLat = latActual;
                prevLon = lonActual;

                const lectura = {
                    latitud: latActual,
                    longitud: lonActual,
                    rumbo: rumbo,
                    velocidad: 40.0,
                    precisionMetros: 8,
                    esSimulada: true
                };

                sesion.ultimaLectura = lectura;
                emitirLectura(sesion, lectura);

                sesion.pasoSimulacion++;
                if (sesion.pasoSimulacion > totalPasos) {
                    detenerSimulacionInterna(sesion);
                    if (sesion.dotNetRef) {
                        sesion.dotNetRef.invokeMethodAsync("NotificarSimulacionFinalizada").catch(function () { });
                    }
                }
            }

            // Obtenemos las calles reales por OSRM (máx. 2.5s) y luego iniciamos el recorrido sobre la ruta real.
            const urlOsrm = "https://router.project-osrm.org/route/v1/driving/"
                + inicioLon + "," + inicioLat + ";" + finLon + "," + finLat
                + "?overview=full&geometries=geojson";

            const controller = typeof AbortController !== "undefined" ? new AbortController() : null;
            const timeoutId = controller ? setTimeout(function () { controller.abort(); }, 2500) : null;

            fetch(urlOsrm, controller ? { signal: controller.signal } : undefined)
                .then(function (resp) { return resp.ok ? resp.json() : null; })
                .then(function (data) {
                    const coords = data && data.routes && data.routes[0] && data.routes[0].geometry && data.routes[0].geometry.coordinates;
                    if (Array.isArray(coords) && coords.length >= 2) {
                        rutaVialSimulada = muestrearRutaVial(coords, totalPasos);
                    }
                })
                .catch(function () { })
                .finally(function () {
                    if (timeoutId !== null) {
                        clearTimeout(timeoutId);
                    }
                    if (!sesiones.has(clave)) {
                        return;
                    }
                    ejecutarPaso();
                    sesion.simulacionId = setInterval(ejecutarPaso, periodo);
                });

            return true;
        },

        detenerSimulacion: function (clave) {
            const sesion = sesiones.get(clave);
            if (!sesion) {
                return;
            }

            detenerSimulacionInterna(sesion);
        },

        /**
         * Detiene por completo watchPosition, intervalos y simulación, liberando memoria.
         */
        detener: function (clave) {
            const sesion = sesiones.get(clave);
            if (!sesion) {
                return;
            }

            detenerWatchReal(sesion);
            detenerSimulacionInterna(sesion);
            sesion.dotNetRef = null;
            sesiones.delete(clave);
        }
    };
})();
