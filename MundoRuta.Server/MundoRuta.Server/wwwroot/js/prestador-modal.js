(function () {
    "use strict";

    let observer = null;
    let keydownHandler = null;
    let contenedorActual = null;
    let bloqueoActivo = false;

    function liberarScroll() {
        document.documentElement.classList.remove("pr-modal-open");
        document.body.classList.remove("pr-modal-open");
        document.body.style.paddingRight = "";
        bloqueoActivo = false;
    }

    function obtenerPortal() {
        return document.querySelector(".prestador-portal");
    }

    function actualizarBloqueoScroll() {
        if (!contenedorActual || !document.contains(contenedorActual)) {
            detener();
            return;
        }

        const hayModal = contenedorActual.querySelector(".pr-modal-backdrop") !== null;
        const haySidebarMovil = contenedorActual.querySelector(".pr-sidebar-backdrop.open") !== null;
        const debeBloquear = hayModal || haySidebarMovil;

        if (debeBloquear && !bloqueoActivo) {
            const anchoBarra = window.innerWidth - document.documentElement.clientWidth;
            document.documentElement.classList.add("pr-modal-open");
            document.body.classList.add("pr-modal-open");
            if (anchoBarra > 0) {
                document.body.style.paddingRight = anchoBarra + "px";
            }
            bloqueoActivo = true;
        } else if (!debeBloquear && bloqueoActivo) {
            liberarScroll();
        }
    }

    function alPresionarTecla(event) {
        if (event.key !== "Escape" || event.defaultPrevented) {
            return;
        }

        if (!contenedorActual || !document.contains(contenedorActual)) {
            detener();
            return;
        }

        const modales = contenedorActual.querySelectorAll(".pr-modal-backdrop");
        if (modales.length > 0) {
            const ultimoModal = modales[modales.length - 1];
            const botonCerrar = ultimoModal.querySelector(".pr-modal__close-btn");

            if (botonCerrar && !botonCerrar.disabled && botonCerrar.getAttribute("aria-disabled") !== "true") {
                event.preventDefault();
                botonCerrar.click();
            }
            return;
        }

        const backdropSidebar = contenedorActual.querySelector(".pr-sidebar-backdrop.open");
        if (backdropSidebar) {
            event.preventDefault();
            backdropSidebar.click();
        }
    }

    function iniciar() {
        detener();

        const portal = obtenerPortal();
        if (!portal) {
            return false;
        }

        contenedorActual = portal;
        keydownHandler = alPresionarTecla;
        document.addEventListener("keydown", keydownHandler);

        if (typeof MutationObserver !== "undefined") {
            observer = new MutationObserver(function () {
                actualizarBloqueoScroll();
            });
            observer.observe(contenedorActual, {
                childList: true,
                subtree: true,
                attributes: true,
                attributeFilter: ["class"]
            });
        }

        actualizarBloqueoScroll();
        return true;
    }

    function detener() {
        if (observer) {
            observer.disconnect();
            observer = null;
        }

        if (keydownHandler) {
            document.removeEventListener("keydown", keydownHandler);
            keydownHandler = null;
        }

        contenedorActual = null;
        liberarScroll();
    }

    window.mundoRutaPrestadorModal = {
        iniciar: iniciar,
        detener: detener
    };
})();
