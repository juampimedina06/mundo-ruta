(function () {
    "use strict";

    const DEFAULT_CENTER = [-34.6037, -58.3816]; // Buenos Aires, Argentina
    const DEFAULT_ZOOM = 12;

    const instancias = new Map();
    const geocodeCache = new Map();
    const watchersGps = new Map();

    // Coordenadas reales conocidas para rutas frecuentes de Córdoba Capital y CABA / GBA (respaldo instantáneo antes de Nominatim).
    const UBICACIONES_CONOCIDAS = [
        // Córdoba Capital
        { clave: "colón 1450", coords: [-31.40940, -64.20160] },
        { clave: "colon 1450", coords: [-31.40940, -64.20160] },
        { clave: "rafael núñez 4200", coords: [-31.36720, -64.23610] },
        { clave: "rafael nunez 4200", coords: [-31.36720, -64.23610] },
        { clave: "chacabuco 850", coords: [-31.42580, -64.18460] },
        { clave: "recta martinolli 6100", coords: [-31.35140, -64.25430] },
        { clave: "juan b. justo 3800", coords: [-31.38370, -64.17950] },
        { clave: "fuerza aérea argentina 2900", coords: [-31.43090, -64.22910] },
        { clave: "fuerza aerea argentina 2900", coords: [-31.43090, -64.22910] },
        { clave: "24 de septiembre 1250", coords: [-31.41260, -64.16740] },
        { clave: "richieri 2650", coords: [-31.44520, -64.17830] },
        { clave: "sabattini 3100", coords: [-31.43750, -64.15180] },
        { clave: "la voz del interior 6800", coords: [-31.34490, -64.21080] },
        { clave: "san juan 620", coords: [-31.42160, -64.19240] },
        { clave: "duarte quirós 3400", coords: [-31.41490, -64.22860] },
        { clave: "duarte quiros 3400", coords: [-31.41490, -64.22860] },
        { clave: "emilio caraffa 2450", coords: [-31.39240, -64.21230] },
        { clave: "vélez sarsfield 4100", coords: [-31.45610, -64.20070] },
        { clave: "velez sarsfield 4100", coords: [-31.45610, -64.20070] },
        { clave: "pueyrredón 480", coords: [-31.42810, -64.19450] },
        { clave: "pueyrredon 480", coords: [-31.42810, -64.19450] },
        { clave: "monseñor pablo cabrera 3900", coords: [-31.37420, -64.20540] },
        { clave: "monsenor pablo cabrera 3900", coords: [-31.37420, -64.20540] },
        { clave: "alem 1750", coords: [-31.39110, -64.16860] },
        { clave: "cruz roja argentina 1100", coords: [-31.43840, -64.19120] },
        { clave: "valparaíso 3600", coords: [-31.45470, -64.18190] },
        { clave: "valparaiso 3600", coords: [-31.45470, -64.18190] },
        { clave: "gauss 5500", coords: [-31.35630, -64.24980] },
        // CABA / GBA
        { clave: "corrientes 1250", coords: [-34.60372, -58.38451] },
        { clave: "parque industrial pilar", coords: [-34.41580, -58.96930] },
        { clave: "santa fe 3200", coords: [-34.58875, -58.41063] },
        { clave: "maipu 1800", coords: [-34.52560, -58.48190] },
        { clave: "maipú 1800", coords: [-34.52560, -58.48190] },
        { clave: "mercado central", coords: [-34.70620, -58.49790] },
        { clave: "cabildo 2040", coords: [-34.56208, -58.45638] },
        { clave: "libertador 6100", coords: [-34.55790, -58.44880] },
        { clave: "yrigoyen 8500", coords: [-34.76060, -58.40270] },
        { clave: "puerto madero", coords: [-34.61180, -58.36350] },
        { clave: "parque industrial garin", coords: [-34.42650, -58.73760] },
        { clave: "parque industrial garín", coords: [-34.42650, -58.73760] },
        { clave: "rivadavia 5400", coords: [-34.61890, -58.44260] },
        { clave: "mitre 750", coords: [-34.66260, -58.36520] },
        { clave: "warnes 1100", coords: [-34.59735, -58.45215] },
        { clave: "panamericana km 32", coords: [-34.47480, -58.65420] },
        { clave: "el talar", coords: [-34.47480, -58.65420] },
        { clave: "cordoba 4500", coords: [-34.59560, -58.42920] },
        { clave: "córdoba 4500", coords: [-34.59560, -58.42920] },
        { clave: "centenario 900", coords: [-34.47160, -58.51420] }
    ];

    function esCoordenadaValida(lat, lng) {
        return typeof lat === "number"
            && typeof lng === "number"
            && Number.isFinite(lat)
            && Number.isFinite(lng)
            && Math.abs(lat) <= 90
            && Math.abs(lng) <= 180
            && !(lat === 0 && lng === 0);
    }

    function escaparHtml(texto) {
        if (!texto) {
            return "";
        }

        return String(texto)
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;")
            .replace(/'/g, "&#39;");
    }

    function buscarUbicacionConocida(texto) {
        const normalizado = String(texto || "").trim().toLowerCase();
        if (!normalizado) {
            return null;
        }

        for (let i = 0; i < UBICACIONES_CONOCIDAS.length; i++) {
            if (normalizado.includes(UBICACIONES_CONOCIDAS[i].clave)) {
                return UBICACIONES_CONOCIDAS[i].coords;
            }
        }

        return null;
    }

    function crearIconoOrigen(temaOscuro) {
        const claseExtra = temaOscuro ? " mr-map-pin--origen-oscuro" : "";
        return L.divIcon({
            className: "mr-map-pin-wrapper",
            html: "<div class=\"mr-map-pin mr-map-pin--origen" + claseExtra + "\"><span></span></div>",
            iconSize: [22, 22],
            iconAnchor: [11, 11]
        });
    }

    function crearIconoDestino(temaOscuro) {
        const claseExtra = temaOscuro ? " mr-map-pin--destino-oscuro" : "";
        return L.divIcon({
            className: "mr-map-pin-wrapper",
            html: "<div class=\"mr-map-pin mr-map-pin--destino" + claseExtra + "\"><span></span></div>",
            iconSize: [24, 24],
            iconAnchor: [12, 12]
        });
    }

    function crearIconoCamion(temaOscuro) {
        const svgCamion =
            "<svg viewBox=\"0 0 24 24\" width=\"18\" height=\"18\" fill=\"#ffffff\" aria-hidden=\"true\">" +
            "<path d=\"M20 8h-3V4H3c-1.1 0-2 .9-2 2v11h2c0 1.66 1.34 3 3 3s3-1.34 3-3h6c0 1.66 1.34 3 3 3s3-1.34 3-3h2v-5l-3-4zM6 18.5c-.83 0-1.5-.67-1.5-1.5s.67-1.5 1.5-1.5 1.5.67 1.5 1.5-.67 1.5-1.5 1.5zm13.5-9l1.96 2.5H17V9.5h2.5zm-1.5 9c-.83 0-1.5-.67-1.5-1.5s.67-1.5 1.5-1.5 1.5.67 1.5 1.5-.67 1.5-1.5 1.5z\"/>" +
            "</svg>";

        const claseTema = temaOscuro ? " mr-map-truck--oscuro" : "";
        return L.divIcon({
            className: "mr-map-truck-wrapper",
            html:
                "<div class=\"mr-map-truck" + claseTema + "\">" +
                "<div class=\"mr-map-truck__pulse\"></div>" +
                "<div class=\"mr-map-truck__badge\">" + svgCamion + "</div>" +
                "</div>",
            iconSize: [42, 42],
            iconAnchor: [21, 21]
        });
    }

    function construirTooltipCamion(nombreChofer, estadoTexto) {
        const chofer = escaparHtml(nombreChofer || "Unidad asignada");
        const estado = estadoTexto ? " · " + escaparHtml(estadoTexto) : "";
        return "<div class=\"mr-map-popup\"><strong>" + chofer + "</strong>" + estado + "</div>";
    }

    function actualizarLineasRuta(instancia) {
        const map = instancia.map;
        const origen = instancia.origenCoords;
        const destino = instancia.destinoCoords;
        const camion = instancia.camionCoords;
        const oscuro = instancia.temaOscuro;

        if (instancia.lineaRecorrida) {
            map.removeLayer(instancia.lineaRecorrida);
            instancia.lineaRecorrida = null;
        }

        if (instancia.lineaRestante) {
            map.removeLayer(instancia.lineaRestante);
            instancia.lineaRestante = null;
        }

        if (instancia.lineaBase) {
            map.removeLayer(instancia.lineaBase);
            instancia.lineaBase = null;
        }

        const colorRecorrido = oscuro ? "#4edea3" : "#006c49";
        const colorRestante = oscuro ? "#feb300" : "#1e3a8a";
        const colorBase = oscuro ? "#38bdf8" : "#475569";

        if (origen && camion) {
            const puntosRecorridos = [origen];
            if (instancia.historialGps.length > 0) {
                for (let i = 0; i < instancia.historialGps.length; i++) {
                    puntosRecorridos.push(instancia.historialGps[i]);
                }
            } else {
                puntosRecorridos.push(camion);
            }

            instancia.lineaRecorrida = L.polyline(puntosRecorridos, {
                color: colorRecorrido,
                weight: 5,
                opacity: 0.92,
                lineCap: "round",
                lineJoin: "round"
            }).addTo(map);
        } else if (instancia.historialGps.length > 1) {
            instancia.lineaRecorrida = L.polyline(instancia.historialGps, {
                color: colorRecorrido,
                weight: 5,
                opacity: 0.92,
                lineCap: "round",
                lineJoin: "round"
            }).addTo(map);
        }

        if (camion && destino) {
            instancia.lineaRestante = L.polyline([camion, destino], {
                color: colorRestante,
                weight: 4,
                opacity: 0.85,
                dashArray: "8 8",
                lineCap: "round"
            }).addTo(map);
        } else if (origen && destino) {
            instancia.lineaBase = L.polyline([origen, destino], {
                color: colorBase,
                weight: 4,
                opacity: 0.75,
                dashArray: "8 8",
                lineCap: "round"
            }).addTo(map);
        }
    }

    function actualizarPolilineasPosicion(instancia, lat, lng) {
        const puntoActual = [lat, lng];

        if (instancia.lineaRecorrida && instancia.origenCoords) {
            const puntos = [instancia.origenCoords];
            for (let i = 0; i < instancia.historialGps.length - 1; i++) {
                puntos.push(instancia.historialGps[i]);
            }
            puntos.push(puntoActual);
            instancia.lineaRecorrida.setLatLngs(puntos);
        }

        if (instancia.lineaRestante && instancia.destinoCoords) {
            instancia.lineaRestante.setLatLngs([puntoActual, instancia.destinoCoords]);
        }
    }

    function ajustarVista(instancia, animar) {
        const puntos = [];
        if (instancia.origenCoords) {
            puntos.push(instancia.origenCoords);
        }
        if (instancia.destinoCoords) {
            puntos.push(instancia.destinoCoords);
        }
        if (instancia.camionCoords) {
            puntos.push(instancia.camionCoords);
        }

        if (puntos.length >= 2) {
            const bounds = L.latLngBounds(puntos);
            instancia.map.fitBounds(bounds, {
                padding: [48, 48],
                maxZoom: 15,
                animate: !!animar
            });
        } else if (puntos.length === 1) {
            instancia.map.setView(puntos[0], 14, { animate: !!animar });
        } else {
            instancia.map.setView(DEFAULT_CENTER, DEFAULT_ZOOM, { animate: false });
        }
    }

    function asegurarMarcadorOrigen(instancia, lat, lng, etiqueta) {
        instancia.origenCoords = [lat, lng];
        const titulo = "Origen: " + escaparHtml(etiqueta || "Punto de retiro");

        if (!instancia.origenMarker) {
            instancia.origenMarker = L.marker([lat, lng], {
                icon: crearIconoOrigen(instancia.temaOscuro),
                zIndexOffset: 200
            }).addTo(instancia.map);
            instancia.origenMarker.bindTooltip(titulo, { direction: "top", offset: [0, -10] });
        } else {
            instancia.origenMarker.setLatLng([lat, lng]);
            instancia.origenMarker.setTooltipContent(titulo);
        }
    }

    function asegurarMarcadorDestino(instancia, lat, lng, etiqueta) {
        instancia.destinoCoords = [lat, lng];
        const titulo = "Destino: " + escaparHtml(etiqueta || "Punto de entrega");

        if (!instancia.destinoMarker) {
            instancia.destinoMarker = L.marker([lat, lng], {
                icon: crearIconoDestino(instancia.temaOscuro),
                zIndexOffset: 250
            }).addTo(instancia.map);
            instancia.destinoMarker.bindTooltip(titulo, { direction: "top", offset: [0, -10] });
        } else {
            instancia.destinoMarker.setLatLng([lat, lng]);
            instancia.destinoMarker.setTooltipContent(titulo);
        }
    }

    function colocarOAnimarCamion(instancia, lat, lng, animar, nombreChofer, estadoTexto) {
        const tooltip = construirTooltipCamion(nombreChofer || instancia.nombreChofer, estadoTexto || instancia.estadoTexto);
        instancia.nombreChofer = nombreChofer || instancia.nombreChofer;
        instancia.estadoTexto = estadoTexto || instancia.estadoTexto;

        if (!instancia.camionMarker) {
            instancia.camionCoords = [lat, lng];
            instancia.historialGps.push([lat, lng]);
            instancia.camionMarker = L.marker([lat, lng], {
                icon: crearIconoCamion(instancia.temaOscuro),
                zIndexOffset: 500
            }).addTo(instancia.map);
            instancia.camionMarker.bindTooltip(tooltip, { direction: "top", offset: [0, -22] });
            actualizarLineasRuta(instancia);
            ajustarVista(instancia, true);
            return;
        }

        instancia.camionMarker.setTooltipContent(tooltip);

        const posActual = instancia.camionMarker.getLatLng();
        const inicioLat = posActual.lat;
        const inicioLng = posActual.lng;
        const cambioMinimo = Math.abs(inicioLat - lat) < 0.000001 && Math.abs(inicioLng - lng) < 0.000001;

        instancia.camionCoords = [lat, lng];

        if (!cambioMinimo) {
            const ultimo = instancia.historialGps[instancia.historialGps.length - 1];
            if (!ultimo || Math.abs(ultimo[0] - lat) > 0.00001 || Math.abs(ultimo[1] - lng) > 0.00001) {
                instancia.historialGps.push([lat, lng]);
                if (instancia.historialGps.length > 200) {
                    instancia.historialGps.shift();
                }
            }
        }

        if (instancia.animacionId) {
            cancelAnimationFrame(instancia.animacionId);
            instancia.animacionId = null;
        }

        if (!animar || cambioMinimo) {
            instancia.camionMarker.setLatLng([lat, lng]);
            actualizarLineasRuta(instancia);
            return;
        }

        actualizarLineasRuta(instancia);

        const duracionMs = 850;
        const inicioTiempo = performance.now();

        function paso(ahora) {
            if (!instancias.has(instancia.elementId) || !instancia.camionMarker) {
                return;
            }

            const progresoLineal = Math.min((ahora - inicioTiempo) / duracionMs, 1);
            const t = progresoLineal < 0.5
                ? 4 * progresoLineal * progresoLineal * progresoLineal
                : 1 - Math.pow(-2 * progresoLineal + 2, 3) / 2;

            const latPaso = inicioLat + (lat - inicioLat) * t;
            const lngPaso = inicioLng + (lng - inicioLng) * t;

            instancia.camionMarker.setLatLng([latPaso, lngPaso]);
            actualizarPolilineasPosicion(instancia, latPaso, lngPaso);

            if (progresoLineal < 1) {
                instancia.animacionId = requestAnimationFrame(paso);
            } else {
                instancia.animacionId = null;
                instancia.camionMarker.setLatLng([lat, lng]);
                actualizarPolilineasPosicion(instancia, lat, lng);
            }
        }

        instancia.animacionId = requestAnimationFrame(paso);

        if (instancia.seguimientoAutomatico) {
            instancia.map.panTo([lat, lng], { animate: true, duration: 0.75 });
        }
    }

    async function geocodificarDireccion(texto) {
        if (!texto || typeof texto !== "string") {
            return null;
        }

        const clave = texto.trim().toLowerCase();
        if (!clave) {
            return null;
        }

        const conocida = buscarUbicacionConocida(clave);
        if (conocida) {
            return conocida;
        }

        if (geocodeCache.has(clave)) {
            return geocodeCache.get(clave);
        }

        try {
            const url = "https://nominatim.openstreetmap.org/search?format=json&limit=1&countrycodes=ar&q=" + encodeURIComponent(texto.trim());
            const respuesta = await fetch(url, {
                headers: {
                    "Accept": "application/json"
                }
            });

            if (!respuesta.ok) {
                geocodeCache.set(clave, null);
                return null;
            }

            const resultados = await respuesta.json();
            if (Array.isArray(resultados) && resultados.length > 0) {
                const lat = parseFloat(resultados[0].lat);
                const lng = parseFloat(resultados[0].lon);
                if (esCoordenadaValida(lat, lng)) {
                    const coords = [lat, lng];
                    geocodeCache.set(clave, coords);
                    return coords;
                }
            }
        } catch (err) {
            // Fallback silencioso si Nominatim no responde o no hay conexión externa.
        }

        geocodeCache.set(clave, null);
        return null;
    }

    async function resolverCoordenadasFaltantes(instancia, opciones) {
        let latO = instancia.origenCoords ? instancia.origenCoords[0] : null;
        let lonO = instancia.origenCoords ? instancia.origenCoords[1] : null;
        let latD = instancia.destinoCoords ? instancia.destinoCoords[0] : null;
        let lonD = instancia.destinoCoords ? instancia.destinoCoords[1] : null;
        let huboCambios = false;

        if (!instancia.origenCoords && opciones.origenTexto) {
            const resOrigen = await geocodificarDireccion(opciones.origenTexto);
            if (!instancias.has(instancia.elementId)) {
                return;
            }

            if (resOrigen) {
                asegurarMarcadorOrigen(instancia, resOrigen[0], resOrigen[1], opciones.origenTexto);
                latO = resOrigen[0];
                lonO = resOrigen[1];
                huboCambios = true;
            }
        }

        if (!instancia.destinoCoords && opciones.destinoTexto) {
            const resDestino = await geocodificarDireccion(opciones.destinoTexto);
            if (!instancias.has(instancia.elementId)) {
                return;
            }

            if (resDestino) {
                asegurarMarcadorDestino(instancia, resDestino[0], resDestino[1], opciones.destinoTexto);
                latD = resDestino[0];
                lonD = resDestino[1];
                huboCambios = true;
            }
        }

        if (huboCambios) {
            actualizarLineasRuta(instancia);
            if (!instancia.camionCoords || !instancia.usuarioMovioMapa) {
                ajustarVista(instancia, true);
            }

            if (instancia.dotNetRef) {
                try {
                    await instancia.dotNetRef.invokeMethodAsync(
                        "NotificarCoordenadasRutaResueltas",
                        latO,
                        lonO,
                        latD,
                        lonD);
                } catch (err) {
                    // El componente pudo haberse desmontado mientras resolvía la geocodificación.
                }
            }
        }
    }

    window.mundoRutaMapa = {
        inicializar: function (elementId, opciones, dotNetRef) {
            if (typeof L === "undefined") {
                console.warn("Leaflet no está disponible todavía.");
                return false;
            }

            const contenedor = document.getElementById(elementId);
            if (!contenedor) {
                return false;
            }

            if (instancias.has(elementId)) {
                window.mundoRutaMapa.destruir(elementId);
            }

            const temaOscuro = !!(opciones && opciones.temaOscuro);
            const mostrarControlZoom = opciones && typeof opciones.mostrarControlZoom === "boolean"
                ? opciones.mostrarControlZoom
                : true;

            const map = L.map(contenedor, {
                center: DEFAULT_CENTER,
                zoom: DEFAULT_ZOOM,
                zoomControl: mostrarControlZoom,
                attributionControl: false,
                scrollWheelZoom: true
            });

            L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
                maxZoom: 19
            }).addTo(map);

            const instancia = {
                elementId: elementId,
                map: map,
                dotNetRef: dotNetRef || null,
                temaOscuro: temaOscuro,
                origenMarker: null,
                destinoMarker: null,
                camionMarker: null,
                lineaRecorrida: null,
                lineaRestante: null,
                lineaBase: null,
                origenCoords: null,
                destinoCoords: null,
                camionCoords: null,
                historialGps: [],
                animacionId: null,
                seguimientoAutomatico: true,
                usuarioMovioMapa: false,
                nombreChofer: opciones ? opciones.nombreChofer : "",
                estadoTexto: opciones ? opciones.estadoTexto : "",
                resizeObserver: null
            };

            map.on("dragstart", function () {
                instancia.seguimientoAutomatico = false;
                instancia.usuarioMovioMapa = true;
            });

            if (typeof ResizeObserver !== "undefined") {
                instancia.resizeObserver = new ResizeObserver(function () {
                    if (instancias.has(elementId)) {
                        map.invalidateSize({ animate: false });
                    }
                });
                instancia.resizeObserver.observe(contenedor);
            }

            instancias.set(elementId, instancia);

            if (opciones) {
                if (esCoordenadaValida(opciones.latOrigen, opciones.lonOrigen)) {
                    asegurarMarcadorOrigen(instancia, opciones.latOrigen, opciones.lonOrigen, opciones.origenTexto);
                }

                if (esCoordenadaValida(opciones.latDestino, opciones.lonDestino)) {
                    asegurarMarcadorDestino(instancia, opciones.latDestino, opciones.lonDestino, opciones.destinoTexto);
                }

                if (esCoordenadaValida(opciones.latChofer, opciones.lonChofer)) {
                    colocarOAnimarCamion(
                        instancia,
                        opciones.latChofer,
                        opciones.lonChofer,
                        false,
                        opciones.nombreChofer,
                        opciones.estadoTexto);
                } else {
                    actualizarLineasRuta(instancia);
                }
            }

            ajustarVista(instancia, false);

            setTimeout(function () {
                if (instancias.has(elementId)) {
                    map.invalidateSize({ animate: false });
                    ajustarVista(instancia, false);
                }
            }, 220);

            if (opciones && (!instancia.origenCoords || !instancia.destinoCoords)) {
                resolverCoordenadasFaltantes(instancia, opciones);
            }

            return true;
        },

        actualizarUbicacion: function (elementId, lat, lng, nombreChofer, estadoTexto) {
            const instancia = instancias.get(elementId);
            if (!instancia || !esCoordenadaValida(lat, lng)) {
                return false;
            }

            const esPrimerPunto = !instancia.camionMarker;
            colocarOAnimarCamion(instancia, lat, lng, !esPrimerPunto, nombreChofer, estadoTexto);

            if (esPrimerPunto && !instancia.usuarioMovioMapa) {
                ajustarVista(instancia, true);
            }

            return true;
        },

        actualizarMetadatos: function (elementId, nombreChofer, estadoTexto) {
            const instancia = instancias.get(elementId);
            if (!instancia) {
                return;
            }

            instancia.nombreChofer = nombreChofer || instancia.nombreChofer;
            instancia.estadoTexto = estadoTexto || instancia.estadoTexto;

            if (instancia.camionMarker) {
                instancia.camionMarker.setTooltipContent(
                    construirTooltipCamion(instancia.nombreChofer, instancia.estadoTexto));
            }
        },

        centrarEnCamion: function (elementId) {
            const instancia = instancias.get(elementId);
            if (!instancia) {
                return;
            }

            instancia.seguimientoAutomatico = true;
            if (instancia.camionCoords) {
                instancia.map.setView(instancia.camionCoords, Math.max(instancia.map.getZoom(), 14), {
                    animate: true,
                    duration: 0.6
                });
            } else {
                ajustarVista(instancia, true);
            }
        },

        ajustarRuta: function (elementId) {
            const instancia = instancias.get(elementId);
            if (!instancia) {
                return;
            }

            instancia.seguimientoAutomatico = false;
            ajustarVista(instancia, true);
        },

        acercar: function (elementId) {
            const instancia = instancias.get(elementId);
            if (instancia) {
                instancia.map.zoomIn();
            }
        },

        alejar: function (elementId) {
            const instancia = instancias.get(elementId);
            if (instancia) {
                instancia.map.zoomOut();
            }
        },

        invalidarTamano: function (elementId) {
            const instancia = instancias.get(elementId);
            if (!instancia) {
                return;
            }

            instancia.map.invalidateSize({ animate: false });
        },

        iniciarSeguimientoGps: function (clave, dotNetRef) {
            if (!navigator.geolocation) {
                if (dotNetRef) {
                    dotNetRef.invokeMethodAsync("NotificarErrorGps", "El navegador no soporta geolocalización.").catch(function () { });
                }
                return false;
            }

            window.mundoRutaMapa.detenerSeguimientoGps(clave);

            let ultimoEnvio = 0;
            const watchId = navigator.geolocation.watchPosition(
                function (pos) {
                    const ahora = Date.now();
                    if (ahora - ultimoEnvio < 2000) {
                        return;
                    }
                    ultimoEnvio = ahora;

                    const lat = pos.coords.latitude;
                    const lng = pos.coords.longitude;
                    if (!esCoordenadaValida(lat, lng)) {
                        return;
                    }

                    if (dotNetRef) {
                        dotNetRef.invokeMethodAsync("NotificarPosicionNavegador", lat, lng).catch(function () { });
                    }
                },
                function (err) {
                    if (dotNetRef) {
                        const mensaje = err && err.code === 1
                            ? "Permiso de ubicación denegado en el navegador."
                            : "No se pudo obtener la señal GPS del dispositivo.";
                        dotNetRef.invokeMethodAsync("NotificarErrorGps", mensaje).catch(function () { });
                    }
                },
                {
                    enableHighAccuracy: true,
                    maximumAge: 4000,
                    timeout: 12000
                }
            );

            watchersGps.set(clave, watchId);
            return true;
        },

        detenerSeguimientoGps: function (clave) {
            if (!watchersGps.has(clave)) {
                return;
            }

            const watchId = watchersGps.get(clave);
            watchersGps.delete(clave);

            if (navigator.geolocation && typeof watchId === "number") {
                try {
                    navigator.geolocation.clearWatch(watchId);
                } catch (err) {
                }
            }
        },

        destruir: function (elementId) {
            const instancia = instancias.get(elementId);
            if (!instancia) {
                return;
            }

            if (instancia.animacionId) {
                cancelAnimationFrame(instancia.animacionId);
                instancia.animacionId = null;
            }

            if (instancia.resizeObserver) {
                instancia.resizeObserver.disconnect();
                instancia.resizeObserver = null;
            }

            instancias.delete(elementId);

            try {
                instancia.map.remove();
            } catch (err) {
                // Ignorar si el DOM ya fue removido por Blazor.
            }
        }
    };
})();
