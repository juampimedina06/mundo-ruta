(function () {
    "use strict";

    const DEFAULT_CENTER = [-34.6037, -58.3816]; // Buenos Aires, Argentina
    const DEFAULT_ZOOM = 12;

    const instancias = new Map();
    const geocodeCache = new Map();
    const rutaCache = new Map();
    const rutaPendiente = new Map();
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

    function distanciaMetros(a, b) {
        if (!a || !b) {
            return Infinity;
        }

        const rad = Math.PI / 180;
        const dLat = (b[0] - a[0]) * rad;
        const dLon = (b[1] - a[1]) * rad;
        const sinLat = Math.sin(dLat / 2);
        const sinLon = Math.sin(dLon / 2);
        const h = sinLat * sinLat + Math.cos(a[0] * rad) * Math.cos(b[0] * rad) * sinLon * sinLon;
        return 6371000 * 2 * Math.atan2(Math.sqrt(h), Math.sqrt(Math.max(0, 1 - h)));
    }

    function claveRuta(desde, hasta) {
        return desde[0].toFixed(4) + "," + desde[1].toFixed(4) + "->" + hasta[0].toFixed(4) + "," + hasta[1].toFixed(4);
    }

    async function obtenerRutaVial(desde, hasta) {
        if (!desde || !hasta || !esCoordenadaValida(desde[0], desde[1]) || !esCoordenadaValida(hasta[0], hasta[1])) {
            return null;
        }

        if (distanciaMetros(desde, hasta) < 25) {
            return [desde, hasta];
        }

        const clave = claveRuta(desde, hasta);
        if (rutaCache.has(clave)) {
            return rutaCache.get(clave);
        }

        if (rutaPendiente.has(clave)) {
            return rutaPendiente.get(clave);
        }

        const promesa = (async function () {
            let timeoutId = null;
            try {
                const controller = typeof AbortController !== "undefined" ? new AbortController() : null;
                if (controller) {
                    timeoutId = setTimeout(function () { controller.abort(); }, 6000);
                }

                const url = "https://router.project-osrm.org/route/v1/driving/"
                    + desde[1] + "," + desde[0] + ";" + hasta[1] + "," + hasta[0]
                    + "?overview=full&geometries=geojson";

                const resp = await fetch(url, controller ? { signal: controller.signal } : undefined);
                if (!resp.ok) {
                    return null;
                }

                const data = await resp.json();
                const coords = data && data.routes && data.routes[0] && data.routes[0].geometry && data.routes[0].geometry.coordinates;
                if (!Array.isArray(coords) || coords.length < 2) {
                    return null;
                }

                const puntos = [];
                for (let i = 0; i < coords.length; i++) {
                    const lng = coords[i][0];
                    const lat = coords[i][1];
                    if (esCoordenadaValida(lat, lng)) {
                        puntos.push([lat, lng]);
                    }
                }

                if (puntos.length >= 2) {
                    if (rutaCache.size > 120) {
                        const primeraClave = rutaCache.keys().next().value;
                        rutaCache.delete(primeraClave);
                    }
                    rutaCache.set(clave, puntos);
                    return puntos;
                }
            } catch (err) {
                // Fallback silencioso a línea recta si OSRM no responde o no hay conexión.
            } finally {
                if (timeoutId !== null) {
                    clearTimeout(timeoutId);
                }
                rutaPendiente.delete(clave);
            }

            return null;
        })();

        rutaPendiente.set(clave, promesa);
        return promesa;
    }

    function obtenerFaseEstado(estadoTexto) {
        const norm = String(estadoTexto || "")
            .trim()
            .toLowerCase()
            .normalize("NFD")
            .replace(/[\u0300-\u036f]/g, "");

        if (norm.includes("asignado")) {
            return "yendo_a_origen";
        }
        if (norm.includes("llegada") || norm.includes("finalizado")) {
            return "finalizado";
        }
        if (norm.includes("carga") || norm.includes("transito")) {
            return "en_viaje";
        }
        return "planificado";
    }

    function construirPuntosTramoActivo(instancia, fase) {
        const origen = instancia.origenCoords;
        const destino = instancia.destinoCoords;
        const camion = instancia.camionCoords;

        if (fase === "yendo_a_origen" && camion && origen) {
            if (instancia.rutaHaciaOrigenPuntos && instancia.rutaHaciaOrigenPuntos.length >= 2) {
                return [camion].concat(instancia.rutaHaciaOrigenPuntos.slice(1));
            }
            return [camion, origen];
        }

        if (camion && destino) {
            if (instancia.rutaRestantePuntos && instancia.rutaRestantePuntos.length >= 2) {
                return [camion].concat(instancia.rutaRestantePuntos.slice(1));
            }
            return [camion, destino];
        }

        return null;
    }

    function dibujarLineasRuta(instancia) {
        const map = instancia.map;
        const origen = instancia.origenCoords;
        const destino = instancia.destinoCoords;
        const camion = instancia.camionCoords;
        const oscuro = instancia.temaOscuro;
        const fase = obtenerFaseEstado(instancia.estadoTexto);

        const capas = ["lineaCasingBase", "lineaCasingRestante", "lineaRecorrida", "lineaRestante", "lineaBase"];
        for (let i = 0; i < capas.length; i++) {
            const nombre = capas[i];
            if (instancia[nombre]) {
                map.removeLayer(instancia[nombre]);
                instancia[nombre] = null;
            }
        }

        const colorCasing = oscuro ? "#020617" : "#ffffff";
        const colorActivo = oscuro ? "#38bdf8" : "#2563eb";
        const colorCompletado = oscuro ? "#4edea3" : "#059669";
        const colorSecundario = oscuro ? "#94a3b8" : "#64748b";
        const colorTrail = oscuro ? "#4edea3" : "#10b981";

        const esRutaBaseReal = !!(instancia.rutaBasePuntos && instancia.rutaBasePuntos.length >= 2);
        const puntosBase = origen && destino
            ? (esRutaBaseReal ? instancia.rutaBasePuntos : [origen, destino])
            : null;

        // 1. Etapa FINALIZADO / LLEGADA A DESTINO: ruta completa Origen -> Destino en verde sólido.
        if (fase === "finalizado" && puntosBase) {
            instancia.lineaCasingBase = L.polyline(puntosBase, {
                color: colorCasing,
                weight: 8,
                opacity: oscuro ? 0.5 : 0.85,
                lineCap: "round",
                lineJoin: "round"
            }).addTo(map);

            instancia.lineaBase = L.polyline(puntosBase, {
                color: colorCompletado,
                weight: 5,
                opacity: 0.94,
                lineCap: "round",
                lineJoin: "round"
            }).addTo(map);
            return;
        }

        // 2. Etapa ASIGNADO (yendo a retirar):
        //    - Tramo siguiente planificado: Origen -> Destino (gris punteado suave)
        //    - Tramo activo protagonista: Camión -> Origen (azul GPS sólido)
        if (fase === "yendo_a_origen" && camion && origen) {
            if (puntosBase) {
                instancia.lineaBase = L.polyline(puntosBase, {
                    color: colorSecundario,
                    weight: 4,
                    opacity: 0.55,
                    dashArray: "7 7",
                    lineCap: "round",
                    lineJoin: "round"
                }).addTo(map);
            }

            const puntosHaciaOrigen = construirPuntosTramoActivo(instancia, fase);
            const esRutaHaciaOrigenReal = !!(instancia.rutaHaciaOrigenPuntos && instancia.rutaHaciaOrigenPuntos.length >= 2);

            instancia.lineaCasingRestante = L.polyline(puntosHaciaOrigen, {
                color: colorCasing,
                weight: 8,
                opacity: oscuro ? 0.55 : 0.9,
                lineCap: "round",
                lineJoin: "round"
            }).addTo(map);

            instancia.lineaRestante = L.polyline(puntosHaciaOrigen, {
                color: colorActivo,
                weight: 5,
                opacity: 0.96,
                dashArray: esRutaHaciaOrigenReal ? null : "8 8",
                lineCap: "round",
                lineJoin: "round"
            }).addTo(map);
            return;
        }

        // 3. Etapa CARGA SUBIDA / EN TRÁNSITO (yendo al destino):
        //    - Una sola ruta protagonista: Camión -> Destino (azul GPS sólido por calles reales)
        //    - Solo si el chofer ya se desplazó con GPS real, muestra su estela recorrida en verde fino.
        if (camion && destino) {
            if (instancia.historialGps.length > 1) {
                instancia.lineaRecorrida = L.polyline(instancia.historialGps, {
                    color: colorTrail,
                    weight: 4,
                    opacity: 0.78,
                    lineCap: "round",
                    lineJoin: "round"
                }).addTo(map);
            }

            const puntosRestantes = construirPuntosTramoActivo(instancia, "en_viaje");
            const esRutaReal = !!(instancia.rutaRestantePuntos && instancia.rutaRestantePuntos.length >= 2);

            instancia.lineaCasingRestante = L.polyline(puntosRestantes, {
                color: colorCasing,
                weight: 8,
                opacity: oscuro ? 0.55 : 0.9,
                lineCap: "round",
                lineJoin: "round"
            }).addTo(map);

            instancia.lineaRestante = L.polyline(puntosRestantes, {
                color: colorActivo,
                weight: 5,
                opacity: 0.96,
                dashArray: esRutaReal ? null : "8 8",
                lineCap: "round",
                lineJoin: "round"
            }).addTo(map);
            return;
        }

        // 4. Sin señal del chofer aún: ruta planificada Origen -> Destino.
        if (puntosBase) {
            instancia.lineaCasingBase = L.polyline(puntosBase, {
                color: colorCasing,
                weight: 8,
                opacity: oscuro ? 0.5 : 0.85,
                lineCap: "round",
                lineJoin: "round"
            }).addTo(map);

            instancia.lineaBase = L.polyline(puntosBase, {
                color: colorActivo,
                weight: 5,
                opacity: 0.88,
                dashArray: esRutaBaseReal ? null : "8 8",
                lineCap: "round",
                lineJoin: "round"
            }).addTo(map);
        }
    }

    function sincronizarRutasViales(instancia, forzar) {
        const origen = instancia.origenCoords;
        const destino = instancia.destinoCoords;
        const camion = instancia.camionCoords;
        const fase = obtenerFaseEstado(instancia.estadoTexto);

        // Siempre aseguramos la ruta base Origen -> Destino cuando hace falta (planificado, asignado o finalizado).
        if (origen && destino && (fase === "planificado" || fase === "yendo_a_origen" || fase === "finalizado" || !camion)) {
            const claveBase = claveRuta(origen, destino);
            if (instancia.claveRutaBase !== claveBase || !instancia.rutaBasePuntos || forzar) {
                instancia.claveRutaBase = claveBase;
                const versionBase = ++instancia.rutaBaseVersion;
                obtenerRutaVial(origen, destino).then(function (puntos) {
                    if (!instancias.has(instancia.elementId) || instancia.rutaBaseVersion !== versionBase || !puntos) {
                        return;
                    }
                    instancia.rutaBasePuntos = puntos;
                    dibujarLineasRuta(instancia);
                });
            }
        }

        if (!camion || fase === "finalizado") {
            return;
        }

        const ahora = Date.now();
        const movioSuficiente = !instancia.ultimoCamionRuta
            || distanciaMetros(instancia.ultimoCamionRuta, camion) >= 120;
        const pasoIntervalo = (ahora - instancia.ultimoFetchRutaMs) >= 10000;

        // Etapa ASIGNADO: ruteo real Camión -> Origen.
        if (fase === "yendo_a_origen" && origen) {
            const faltaRutaOrigen = !instancia.rutaHaciaOrigenPuntos;
            if (forzar || faltaRutaOrigen || (movioSuficiente && pasoIntervalo)) {
                instancia.ultimoCamionRuta = camion.slice();
                instancia.ultimoFetchRutaMs = ahora;
                const version = ++instancia.rutaVersion;

                obtenerRutaVial(camion, origen).then(function (puntos) {
                    if (!instancias.has(instancia.elementId) || instancia.rutaVersion !== version || !puntos) {
                        return;
                    }
                    instancia.rutaHaciaOrigenPuntos = puntos;
                    dibujarLineasRuta(instancia);
                });
            }
            return;
        }

        // Etapa CARGA SUBIDA / EN TRÁNSITO: ruteo real Camión -> Destino.
        if (destino) {
            const faltaRutaDestino = !instancia.rutaRestantePuntos;
            if (forzar || faltaRutaDestino || (movioSuficiente && pasoIntervalo)) {
                instancia.ultimoCamionRuta = camion.slice();
                instancia.ultimoFetchRutaMs = ahora;
                const version = ++instancia.rutaVersion;

                obtenerRutaVial(camion, destino).then(function (puntos) {
                    if (!instancias.has(instancia.elementId) || instancia.rutaVersion !== version || !puntos) {
                        return;
                    }
                    instancia.rutaRestantePuntos = puntos;
                    dibujarLineasRuta(instancia);
                });
            }
        }
    }

    function actualizarLineasRuta(instancia, forzarRutaVial) {
        dibujarLineasRuta(instancia);
        sincronizarRutasViales(instancia, !!forzarRutaVial);
    }

    function actualizarPolilineasPosicion(instancia, lat, lng) {
        const puntoActual = [lat, lng];
        const fase = obtenerFaseEstado(instancia.estadoTexto);

        if (instancia.lineaRecorrida && instancia.historialGps.length > 0) {
            const puntosTrail = instancia.historialGps.slice(0, -1);
            puntosTrail.push(puntoActual);
            if (puntosTrail.length >= 2) {
                instancia.lineaRecorrida.setLatLngs(puntosTrail);
            }
        }

        if (instancia.lineaRestante) {
            let puntosActivos = null;
            if (fase === "yendo_a_origen" && instancia.origenCoords) {
                puntosActivos = instancia.rutaHaciaOrigenPuntos && instancia.rutaHaciaOrigenPuntos.length >= 2
                    ? [puntoActual].concat(instancia.rutaHaciaOrigenPuntos.slice(1))
                    : [puntoActual, instancia.origenCoords];
            } else if (instancia.destinoCoords) {
                puntosActivos = instancia.rutaRestantePuntos && instancia.rutaRestantePuntos.length >= 2
                    ? [puntoActual].concat(instancia.rutaRestantePuntos.slice(1))
                    : [puntoActual, instancia.destinoCoords];
            }

            if (puntosActivos) {
                instancia.lineaRestante.setLatLngs(puntosActivos);
                if (instancia.lineaCasingRestante) {
                    instancia.lineaCasingRestante.setLatLngs(puntosActivos);
                }
            }
        }
    }

    function calcularPaddingVista(instancia) {
        let top = 48;
        let bottom = 48;
        let left = 40;
        let right = 40;

        const contenedor = instancia.map && instancia.map.getContainer ? instancia.map.getContainer() : null;
        const padre = contenedor ? contenedor.parentElement : null;

        if (contenedor && padre) {
            const altoMapa = contenedor.offsetHeight || 0;
            const anchoMapa = contenedor.offsetWidth || 0;
            const maxPadVertical = Math.max(36, Math.floor(altoMapa * 0.32));

            if (anchoMapa > 0 && anchoMapa < 480) {
                left = 28;
                right = 28;
            }

            const hudSuperior = padre.querySelector(".cn-nav-hud");
            if (hudSuperior && hudSuperior.offsetHeight > 0) {
                top = Math.min(maxPadVertical, hudSuperior.offsetHeight + 22);
            }

            const pillsInferior = padre.querySelector(".cn-nav-bottom-pills");
            if (pillsInferior && pillsInferior.offsetHeight > 0) {
                bottom = Math.min(maxPadVertical, pillsInferior.offsetHeight + 22);
            }
        }

        return {
            paddingTopLeft: [left, top],
            paddingBottomRight: [right, bottom]
        };
    }

    function ajustarVista(instancia, animar) {
        const puntos = [];
        const fase = obtenerFaseEstado(instancia.estadoTexto);

        if (instancia.origenCoords) {
            puntos.push(instancia.origenCoords);
        }
        if (instancia.destinoCoords) {
            puntos.push(instancia.destinoCoords);
        }
        if (instancia.camionCoords) {
            // En etapa llegada/finalizado, si el GPS de prueba está muy lejos (>50 km) del destino,
            // encuadramos la ruta completada Origen -> Destino para evitar que el mapa se aleje a todo el país.
            const excluirCamionLejano = fase === "finalizado"
                && instancia.origenCoords
                && instancia.destinoCoords
                && distanciaMetros(instancia.camionCoords, instancia.destinoCoords) > 50000;

            if (!excluirCamionLejano) {
                puntos.push(instancia.camionCoords);
            }
        }

        if (puntos.length >= 2) {
            const bounds = L.latLngBounds(puntos);
            const pad = calcularPaddingVista(instancia);
            instancia.map.fitBounds(bounds, {
                paddingTopLeft: pad.paddingTopLeft,
                paddingBottomRight: pad.paddingBottomRight,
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

    const GEOCODE_STORAGE_KEY = "mr_geocodes_usuario_v1";

    function leerGeocodesGuardados() {
        try {
            const raw = localStorage.getItem(GEOCODE_STORAGE_KEY);
            if (!raw) {
                return {};
            }
            const parsed = JSON.parse(raw);
            return parsed && typeof parsed === "object" ? parsed : {};
        } catch (err) {
            return {};
        }
    }

    function guardarGeocodeEnStorage(texto, lat, lng) {
        if (!texto || !esCoordenadaValida(lat, lng)) {
            return;
        }

        const clave = String(texto).trim().toLowerCase();
        if (!clave) {
            return;
        }

        geocodeCache.set(clave, [lat, lng]);

        try {
            const mapa = leerGeocodesGuardados();
            const claves = Object.keys(mapa);
            if (claves.length >= 100) {
                delete mapa[claves[0]];
            }
            mapa[clave] = [lat, lng];
            localStorage.setItem(GEOCODE_STORAGE_KEY, JSON.stringify(mapa));
        } catch (err) {
        }
    }

    function buscarGeocodeEnStorage(clave) {
        const mapa = leerGeocodesGuardados();
        const coords = mapa[clave];
        if (Array.isArray(coords) && coords.length === 2 && esCoordenadaValida(coords[0], coords[1])) {
            return [coords[0], coords[1]];
        }
        return null;
    }

    function recortarDireccion(texto, maxLen) {
        const limpio = String(texto || "").replace(/\s+/g, " ").trim();
        if (limpio.length <= maxLen) {
            return limpio;
        }
        return limpio.slice(0, maxLen).trim().replace(/[,\s]+$/, "");
    }

    function unirPartesUnicas(partes) {
        const resultado = [];
        const vistos = new Set();
        for (let i = 0; i < partes.length; i++) {
            const valor = String(partes[i] || "").trim();
            if (!valor) {
                continue;
            }
            const norm = valor.toLowerCase();
            if (vistos.has(norm)) {
                continue;
            }
            vistos.add(norm);
            resultado.push(valor);
        }
        return resultado;
    }

    function extraerNumeroAltura(consulta) {
        const texto = String(consulta || "").trim();
        if (!texto) {
            return null;
        }

        // Evita tomar números que forman parte de nombres de calles tipo "24 de Septiembre" o "9 de Julio"
        const sinFechas = texto.replace(/\b\d{1,2}\s+de\s+[a-záéíóúñ]+/gi, " ");
        const coincidencia = sinFechas.match(/(?:^|[\s,])(\d{1,5})(?:\s|,|$)/);
        return coincidencia ? coincidencia[1] : null;
    }

    function capitalizarPalabras(texto) {
        const minusculas = new Set(["de", "del", "la", "las", "el", "los", "y", "e", "en", "a", "al", "san", "santa"]);
        return String(texto || "")
            .toLowerCase()
            .split(/\s+/)
            .map(function (palabra, idx) {
                if (!palabra) {
                    return "";
                }
                if (palabra === "av" || palabra === "av.") {
                    return "Av.";
                }
                if (palabra === "bv" || palabra === "bv." || palabra === "bvd" || palabra === "bvd.") {
                    return "Bv.";
                }
                if (idx > 0 && minusculas.has(palabra)) {
                    return palabra;
                }
                return palabra.charAt(0).toUpperCase() + palabra.slice(1);
            })
            .join(" ")
            .trim();
    }

    function formatearSugerenciaGeoref(dir) {
        if (!dir || !dir.ubicacion) {
            return null;
        }

        const lat = parseFloat(dir.ubicacion.lat);
        const lng = parseFloat(dir.ubicacion.lon);
        if (!esCoordenadaValida(lat, lng)) {
            return null;
        }

        const nombreCalleRaw = dir.calle && dir.calle.nombre ? dir.calle.nombre : "";
        const alturaVal = dir.altura && dir.altura.valor ? String(dir.altura.valor) : "";
        if (!nombreCalleRaw) {
            return null;
        }

        const calle = capitalizarPalabras(nombreCalleRaw);
        const lineaPrincipal = alturaVal ? (calle + " " + alturaVal) : calle;
        const localidad = dir.localidad_censal && dir.localidad_censal.nombre ? dir.localidad_censal.nombre : "";
        const provincia = dir.provincia && dir.provincia.nombre ? dir.provincia.nombre : "";

        const partesTexto = unirPartesUnicas([lineaPrincipal, localidad, provincia]);
        const texto = recortarDireccion(partesTexto.join(", "), 98);
        if (texto.length < 3) {
            return null;
        }

        const partesSec = unirPartesUnicas([localidad, provincia, "Argentina"]);
        return {
            texto: texto,
            principal: recortarDireccion(lineaPrincipal, 70),
            secundario: recortarDireccion(partesSec.join(", "), 85),
            lat: lat,
            lon: lng,
            tieneAltura: !!alturaVal
        };
    }

    function formatearSugerenciaPhoton(feature, numeroFallback) {
        if (!feature || !feature.properties || !feature.geometry || !Array.isArray(feature.geometry.coordinates)) {
            return null;
        }

        const p = feature.properties;
        const cc = String(p.countrycode || "").toUpperCase();
        const country = String(p.country || "").toLowerCase();
        if (cc && cc !== "AR") {
            return null;
        }
        if (!cc && country && !country.includes("argentina")) {
            return null;
        }

        const lng = parseFloat(feature.geometry.coordinates[0]);
        const lat = parseFloat(feature.geometry.coordinates[1]);
        if (!esCoordenadaValida(lat, lng)) {
            return null;
        }

        const alturaEfectiva = p.housenumber ? String(p.housenumber) : (numeroFallback || "");
        let lineaPrincipal = "";
        if (p.street && alturaEfectiva) {
            lineaPrincipal = p.street + " " + alturaEfectiva;
        } else if (p.street) {
            lineaPrincipal = p.street;
        } else if (p.name) {
            const esTipoCalle = p.osm_key === "highway";
            lineaPrincipal = (esTipoCalle && alturaEfectiva && !/\d+$/.test(p.name))
                ? (p.name + " " + alturaEfectiva)
                : p.name;
        } else {
            return null;
        }

        if (p.name && p.street && p.name.toLowerCase() !== p.street.toLowerCase() && !p.housenumber && !numeroFallback) {
            lineaPrincipal = p.name + ", " + p.street;
        }

        const ciudad = p.city || p.town || p.village || p.locality || "";
        const barrio = p.district || p.suburb || "";
        const provincia = p.state || "";

        const partesTexto = unirPartesUnicas([lineaPrincipal, barrio, ciudad, provincia]);
        const texto = recortarDireccion(partesTexto.join(", "), 98);
        if (texto.length < 3) {
            return null;
        }

        const partesSec = unirPartesUnicas([barrio, ciudad, provincia, "Argentina"]);
        return {
            texto: texto,
            principal: recortarDireccion(lineaPrincipal, 70),
            secundario: recortarDireccion(partesSec.join(", "), 85),
            lat: lat,
            lon: lng,
            tieneAltura: !!p.housenumber
        };
    }

    function formatearSugerenciaNominatim(item, numeroFallback) {
        if (!item) {
            return null;
        }

        const lat = parseFloat(item.lat);
        const lng = parseFloat(item.lon);
        if (!esCoordenadaValida(lat, lng)) {
            return null;
        }

        const a = item.address || {};
        const calle = a.road || a.pedestrian || a.footway || a.avenue || "";
        const numeroReal = a.house_number ? String(a.house_number) : "";
        const numero = numeroReal || (numeroFallback || "");
        const nombreLugar = a.amenity || a.building || a.shop || a.tourism || item.name || "";
        const barrio = a.neighbourhood || a.suburb || a.quarter || "";
        const ciudad = a.city || a.town || a.village || a.municipality || "";
        const provincia = a.state || "";

        let lineaPrincipal = "";
        if (calle && numero) {
            lineaPrincipal = calle + " " + numero;
        } else if (calle) {
            lineaPrincipal = calle;
        } else if (nombreLugar) {
            lineaPrincipal = nombreLugar;
        } else if (item.display_name) {
            lineaPrincipal = String(item.display_name).split(",")[0];
        } else {
            return null;
        }

        const partesTexto = unirPartesUnicas([lineaPrincipal, barrio, ciudad, provincia]);
        const texto = recortarDireccion(partesTexto.join(", "), 98);
        if (texto.length < 3) {
            return null;
        }

        const partesSec = unirPartesUnicas([barrio, ciudad, provincia, "Argentina"]);
        return {
            texto: texto,
            principal: recortarDireccion(lineaPrincipal, 70),
            secundario: recortarDireccion(partesSec.join(", "), 85),
            lat: lat,
            lon: lng,
            tieneAltura: !!numeroReal
        };
    }

    async function buscarEnGeorefAr(consulta) {
        let timeoutId = null;
        try {
            const controller = typeof AbortController !== "undefined" ? new AbortController() : null;
            if (controller) {
                timeoutId = setTimeout(function () { controller.abort(); }, 4500);
            }

            const url = "https://apis.datos.gob.ar/georef/api/direcciones?direccion="
                + encodeURIComponent(consulta) + "&max=5";

            const resp = await fetch(url, controller ? { signal: controller.signal } : undefined);
            if (!resp.ok) {
                return [];
            }

            const data = await resp.json();
            if (!data || !Array.isArray(data.direcciones)) {
                return [];
            }

            const lista = [];
            for (let i = 0; i < data.direcciones.length; i++) {
                const item = formatearSugerenciaGeoref(data.direcciones[i]);
                if (item) {
                    lista.push(item);
                }
            }
            return lista;
        } catch (err) {
            return [];
        } finally {
            if (timeoutId !== null) {
                clearTimeout(timeoutId);
            }
        }
    }

    async function buscarDireccionesArgentina(consulta) {
        const texto = String(consulta || "").trim();
        if (texto.length < 3) {
            return [];
        }

        const numeroEscrito = extraerNumeroAltura(texto);
        const sugerencias = [];
        const clavesVistas = new Set();

        function agregarSiUnica(item) {
            if (!item || !item.texto) {
                return;
            }
            const clave = item.texto.toLowerCase();
            if (clavesVistas.has(clave)) {
                return;
            }
            clavesVistas.add(clave);
            sugerencias.push(item);
        }

        // 1. Si el usuario escribió una altura/número, consultamos Georef AR oficial (alturas exactas de Argentina)
        if (numeroEscrito) {
            const resultadosGeoref = await buscarEnGeorefAr(texto);
            for (let i = 0; i < resultadosGeoref.length && sugerencias.length < 5; i++) {
                agregarSiUnica(resultadosGeoref[i]);
            }
        }

        if (sugerencias.length >= 4) {
            return sugerencias.slice(0, 5);
        }

        // 2. Photon (OpenStreetMap typeahead rápido con sesgo a Córdoba / Argentina)
        let timeoutId = null;
        try {
            const controller = typeof AbortController !== "undefined" ? new AbortController() : null;
            if (controller) {
                timeoutId = setTimeout(function () { controller.abort(); }, 4500);
            }

            const urlPhoton = "https://photon.komoot.io/api/?q=" + encodeURIComponent(texto)
                + "&limit=8&lat=-31.4201&lon=-64.1888";

            const resp = await fetch(urlPhoton, controller ? { signal: controller.signal } : undefined);
            if (resp.ok) {
                const data = await resp.json();
                if (data && Array.isArray(data.features)) {
                    for (let i = 0; i < data.features.length && sugerencias.length < 5; i++) {
                        agregarSiUnica(formatearSugerenciaPhoton(data.features[i], numeroEscrito));
                    }
                }
            }
        } catch (err) {
            // Fallback a Nominatim abajo.
        } finally {
            if (timeoutId !== null) {
                clearTimeout(timeoutId);
            }
        }

        if (sugerencias.length >= 3) {
            return sugerencias.slice(0, 5);
        }

        // 3. Fallback / complemento con Nominatim (exacto por calle y altura en Argentina)
        let timeoutNom = null;
        try {
            const controllerNom = typeof AbortController !== "undefined" ? new AbortController() : null;
            if (controllerNom) {
                timeoutNom = setTimeout(function () { controllerNom.abort(); }, 5000);
            }

            const urlNom = "https://nominatim.openstreetmap.org/search?format=json&addressdetails=1&countrycodes=ar&limit=6&accept-language=es&q="
                + encodeURIComponent(texto);

            const respNom = await fetch(urlNom, {
                headers: { "Accept": "application/json" },
                signal: controllerNom ? controllerNom.signal : undefined
            });

            if (respNom.ok) {
                const resultados = await respNom.json();
                if (Array.isArray(resultados)) {
                    for (let i = 0; i < resultados.length && sugerencias.length < 5; i++) {
                        agregarSiUnica(formatearSugerenciaNominatim(resultados[i], numeroEscrito));
                    }
                }
            }
        } catch (err) {
        } finally {
            if (timeoutNom !== null) {
                clearTimeout(timeoutNom);
            }
        }

        return sugerencias.slice(0, 5);
    }

    function obtenerPosicionNavegadorUnaVez() {
        return new Promise(function (resolve, reject) {
            if (!navigator.geolocation) {
                reject(new Error("Tu navegador no soporta geolocalización."));
                return;
            }

            navigator.geolocation.getCurrentPosition(
                function (pos) {
                    resolve(pos);
                },
                function (err) {
                    if (err && err.code === 1) {
                        reject(new Error("Permiso de ubicación denegado en el navegador."));
                        return;
                    }

                    // En PC/notebook sin chip GPS, reintentamos con ubicación por Wi-Fi/red.
                    navigator.geolocation.getCurrentPosition(
                        function (posRed) {
                            resolve(posRed);
                        },
                        function (errRed) {
                            if (errRed && errRed.code === 1) {
                                reject(new Error("Permiso de ubicación denegado en el navegador."));
                            } else {
                                reject(new Error("No pudimos detectar tu ubicación actual. Verificá los permisos de ubicación."));
                            }
                        },
                        { enableHighAccuracy: false, maximumAge: 60000, timeout: 15000 }
                    );
                },
                { enableHighAccuracy: true, maximumAge: 15000, timeout: 9000 }
            );
        });
    }

    async function geocodificarInversaArcGis(lat, lng) {
        let timeoutId = null;
        try {
            const controller = typeof AbortController !== "undefined" ? new AbortController() : null;
            if (controller) {
                timeoutId = setTimeout(function () { controller.abort(); }, 5000);
            }

            const url = "https://geocode.arcgis.com/arcgis/rest/services/World/GeocodeServer/reverseGeocode?f=pjson&langCode=es&location="
                + encodeURIComponent(lng + "," + lat);

            const resp = await fetch(url, controller ? { signal: controller.signal } : undefined);
            if (!resp.ok) {
                return null;
            }

            const data = await resp.json();
            const a = data && data.address;
            if (!a) {
                return null;
            }

            const direccionCalle = a.Address || a.ShortLabel || "";
            const barrio = a.Neighborhood || "";
            const ciudad = a.City || a.Subregion || "";
            const provincia = a.Region || "";

            if (!direccionCalle) {
                return null;
            }

            const partes = unirPartesUnicas([direccionCalle, barrio, ciudad, provincia]);
            const texto = recortarDireccion(partes.join(", "), 98);
            if (texto.length < 3) {
                return null;
            }

            return {
                texto: texto,
                tieneAltura: !!(a.AddNum || /\d/.test(direccionCalle))
            };
        } catch (err) {
            return null;
        } finally {
            if (timeoutId !== null) {
                clearTimeout(timeoutId);
            }
        }
    }

    async function geocodificarInversa(lat, lng) {
        let mejorSinAltura = null;

        // 1. ArcGIS reverse (suele devolver calle + número exacto de casa en Argentina, incluso donde OSM no tiene alturas)
        const resArc = await geocodificarInversaArcGis(lat, lng);
        if (resArc && resArc.texto) {
            if (resArc.tieneAltura) {
                return resArc;
            }
            mejorSinAltura = resArc;
        }

        // 2. Nominatim reverse (OpenStreetMap en español)
        let timeoutNom = null;
        try {
            const controller = typeof AbortController !== "undefined" ? new AbortController() : null;
            if (controller) {
                timeoutNom = setTimeout(function () { controller.abort(); }, 6000);
            }

            const url = "https://nominatim.openstreetmap.org/reverse?format=json&addressdetails=1&zoom=18&accept-language=es&lat="
                + encodeURIComponent(lat) + "&lon=" + encodeURIComponent(lng);

            const resp = await fetch(url, {
                headers: { "Accept": "application/json" },
                signal: controller ? controller.signal : undefined
            });

            if (resp.ok) {
                const data = await resp.json();
                const formateada = formatearSugerenciaNominatim(data);
                if (formateada && formateada.texto) {
                    if (formateada.tieneAltura) {
                        return { texto: formateada.texto, tieneAltura: true };
                    }
                    if (!mejorSinAltura) {
                        mejorSinAltura = { texto: formateada.texto, tieneAltura: false };
                    }
                }
            }
        } catch (err) {
        } finally {
            if (timeoutNom !== null) {
                clearTimeout(timeoutNom);
            }
        }

        // 3. Respaldo con Photon reverse
        let timeoutPh = null;
        try {
            const controllerPh = typeof AbortController !== "undefined" ? new AbortController() : null;
            if (controllerPh) {
                timeoutPh = setTimeout(function () { controllerPh.abort(); }, 5000);
            }

            const urlPh = "https://photon.komoot.io/reverse?lat="
                + encodeURIComponent(lat) + "&lon=" + encodeURIComponent(lng);

            const respPh = await fetch(urlPh, controllerPh ? { signal: controllerPh.signal } : undefined);
            if (respPh.ok) {
                const dataPh = await respPh.json();
                if (dataPh && Array.isArray(dataPh.features) && dataPh.features.length > 0) {
                    const formateadaPh = formatearSugerenciaPhoton(dataPh.features[0]);
                    if (formateadaPh && formateadaPh.texto) {
                        if (formateadaPh.tieneAltura) {
                            return { texto: formateadaPh.texto, tieneAltura: true };
                        }
                        if (!mejorSinAltura) {
                            mejorSinAltura = { texto: formateadaPh.texto, tieneAltura: false };
                        }
                    }
                }
            }
        } catch (err) {
        } finally {
            if (timeoutPh !== null) {
                clearTimeout(timeoutPh);
            }
        }

        return mejorSinAltura;
    }

    async function obtenerDireccionActualUsuario() {
        try {
            const pos = await obtenerPosicionNavegadorUnaVez();
            const lat = pos && pos.coords ? pos.coords.latitude : NaN;
            const lng = pos && pos.coords ? pos.coords.longitude : NaN;

            if (!esCoordenadaValida(lat, lng)) {
                return { exito: false, texto: "", lat: 0, lon: 0, tieneAltura: false, error: "No obtuvimos coordenadas válidas de tu dispositivo." };
            }

            const resInv = await geocodificarInversa(lat, lng);
            let direccion = resInv && resInv.texto ? resInv.texto : null;
            const tieneAltura = !!(resInv && resInv.tieneAltura);
            if (!direccion) {
                direccion = "Ubicación GPS (" + lat.toFixed(5) + ", " + lng.toFixed(5) + ")";
            }

            guardarGeocodeEnStorage(direccion, lat, lng);
            return { exito: true, texto: direccion, lat: lat, lon: lng, tieneAltura: tieneAltura, error: null };
        } catch (err) {
            return {
                exito: false,
                texto: "",
                lat: 0,
                lon: 0,
                tieneAltura: false,
                error: (err && err.message) ? err.message : "No pudimos obtener tu ubicación actual."
            };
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

        const guardadaUsuario = buscarGeocodeEnStorage(clave);
        if (guardadaUsuario) {
            return guardadaUsuario;
        }

        const conocida = buscarUbicacionConocida(clave);
        if (conocida) {
            return conocida;
        }

        if (geocodeCache.has(clave)) {
            return geocodeCache.get(clave);
        }

        if (extraerNumeroAltura(texto)) {
            const resGeoref = await buscarEnGeorefAr(texto.trim());
            if (resGeoref.length > 0 && esCoordenadaValida(resGeoref[0].lat, resGeoref[0].lon)) {
                const coordsGeoref = [resGeoref[0].lat, resGeoref[0].lon];
                geocodeCache.set(clave, coordsGeoref);
                return coordsGeoref;
            }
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
                lineaCasingBase: null,
                lineaCasingRestante: null,
                origenCoords: null,
                destinoCoords: null,
                camionCoords: null,
                rutaBasePuntos: null,
                rutaHaciaOrigenPuntos: null,
                rutaRestantePuntos: null,
                claveRutaBase: null,
                ultimoCamionRuta: null,
                ultimoFetchRutaMs: 0,
                rutaVersion: 0,
                rutaBaseVersion: 0,
                historialGps: [],
                animacionId: null,
                seguimientoAutomatico: true,
                usuarioMovioMapa: false,
                nombreChofer: opciones ? opciones.nombreChofer : "",
                estadoTexto: opciones ? opciones.estadoTexto : "",
                resizeObserver: null,
                intersectionObserver: null,
                onWindowResize: null,
                resizeDebounceId: null,
                tuvoDimensiones: false,
                timersInvalidacion: [],
                rafInvalidacion: null
            };

            function refrescarTamano(reencuadrar) {
                if (!instancias.has(elementId)) {
                    return;
                }
                if (contenedor.offsetWidth <= 0 || contenedor.offsetHeight <= 0) {
                    return;
                }

                const esPrimeraMedicion = !instancia.tuvoDimensiones;
                instancia.tuvoDimensiones = true;

                map.invalidateSize({ animate: false, pan: false });
                if ((reencuadrar || esPrimeraMedicion) && !instancia.usuarioMovioMapa) {
                    ajustarVista(instancia, false);
                }
            }

            function programarRefrescoResize(reencuadrar) {
                refrescarTamano(reencuadrar);
                if (instancia.resizeDebounceId !== null) {
                    clearTimeout(instancia.resizeDebounceId);
                }
                instancia.resizeDebounceId = setTimeout(function () {
                    instancia.resizeDebounceId = null;
                    refrescarTamano(reencuadrar);
                }, 160);
            }

            map.on("dragstart", function () {
                instancia.seguimientoAutomatico = false;
                instancia.usuarioMovioMapa = true;
            });

            if (typeof ResizeObserver !== "undefined") {
                instancia.resizeObserver = new ResizeObserver(function () {
                    programarRefrescoResize(!instancia.tuvoDimensiones);
                });
                instancia.resizeObserver.observe(contenedor);
            }

            instancia.onWindowResize = function () {
                programarRefrescoResize(true);
            };
            window.addEventListener("resize", instancia.onWindowResize, { passive: true });
            window.addEventListener("orientationchange", instancia.onWindowResize, { passive: true });

            if (typeof IntersectionObserver !== "undefined") {
                instancia.intersectionObserver = new IntersectionObserver(function (entries) {
                    for (let i = 0; i < entries.length; i++) {
                        if (entries[i].isIntersecting) {
                            refrescarTamano(true);
                            break;
                        }
                    }
                }, { threshold: 0.05 });
                instancia.intersectionObserver.observe(contenedor);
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

            instancia.rafInvalidacion = requestAnimationFrame(function () {
                instancia.rafInvalidacion = null;
                refrescarTamano(true);
            });

            const demorasInvalidacion = [120, 320, 650];
            for (let i = 0; i < demorasInvalidacion.length; i++) {
                const timerId = setTimeout(function () {
                    refrescarTamano(true);
                }, demorasInvalidacion[i]);
                instancia.timersInvalidacion.push(timerId);
            }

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

            const faseAnterior = obtenerFaseEstado(instancia.estadoTexto);
            instancia.nombreChofer = nombreChofer || instancia.nombreChofer;
            instancia.estadoTexto = estadoTexto || instancia.estadoTexto;
            const faseNueva = obtenerFaseEstado(instancia.estadoTexto);

            if (instancia.camionMarker) {
                instancia.camionMarker.setTooltipContent(
                    construirTooltipCamion(instancia.nombreChofer, instancia.estadoTexto));
            }

            if (faseAnterior !== faseNueva) {
                actualizarLineasRuta(instancia, true);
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

        buscarDirecciones: function (consulta) {
            return buscarDireccionesArgentina(consulta);
        },

        obtenerDireccionActual: function () {
            return obtenerDireccionActualUsuario();
        },

        guardarDireccionVerificada: function (texto, lat, lng) {
            guardarGeocodeEnStorage(texto, lat, lng);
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

            if (instancia.rafInvalidacion) {
                cancelAnimationFrame(instancia.rafInvalidacion);
                instancia.rafInvalidacion = null;
            }

            if (instancia.resizeDebounceId !== null) {
                clearTimeout(instancia.resizeDebounceId);
                instancia.resizeDebounceId = null;
            }

            if (instancia.onWindowResize) {
                window.removeEventListener("resize", instancia.onWindowResize);
                window.removeEventListener("orientationchange", instancia.onWindowResize);
                instancia.onWindowResize = null;
            }

            if (Array.isArray(instancia.timersInvalidacion)) {
                for (let i = 0; i < instancia.timersInvalidacion.length; i++) {
                    clearTimeout(instancia.timersInvalidacion[i]);
                }
                instancia.timersInvalidacion = [];
            }

            if (instancia.resizeObserver) {
                instancia.resizeObserver.disconnect();
                instancia.resizeObserver = null;
            }

            if (instancia.intersectionObserver) {
                instancia.intersectionObserver.disconnect();
                instancia.intersectionObserver = null;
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
