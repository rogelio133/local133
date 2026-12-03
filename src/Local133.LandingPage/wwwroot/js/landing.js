// Portada: menú del celular, secciones que aparecen al hacer scroll, video del hero y carruseles (pasos y precios). Sin librerías. Sin
// JS la página se ve completa: el panel del menú queda abierto, nada se oculta y las pistas se deslizan con el dedo
// (@media (scripting: none) en el SCSS).
(function () {
    'use strict';

    var reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
    var desktopNav = window.matchMedia('(min-width: 992px)'); // lg: el menú va en la barra

    // --- Menú del celular -------------------------------------------------
    // El panel abre con .is-open (altura 0fr → 1fr y opacidad en CSS). Cerrado queda en visibility: hidden, así que
    // sus enlaces no se pueden enfocar. Se cierra al elegir un enlace, con Esc y al pasar a escritorio.
    (function initMenu() {
        var toggle = document.querySelector('[data-menu-toggle]');
        var panel = document.querySelector('[data-menu-panel]');
        if (!toggle || !panel) {
            return;
        }

        function setOpen(open) {
            panel.classList.toggle('is-open', open);
            toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
            toggle.setAttribute('aria-label', open ? toggle.dataset.labelClose : toggle.dataset.labelOpen);
        }

        function isOpen() {
            return panel.classList.contains('is-open');
        }

        toggle.addEventListener('click', function () {
            setOpen(!isOpen());
        });

        // Un ancla de la misma página: el panel se cierra al instante (sin transición) y luego se salta, porque si se
        // cerrara animado mientras el navegador desplaza la página, el destino quedaría corrido la altura del panel.
        panel.addEventListener('click', function (event) {
            var link = event.target.closest('a');
            if (!link) {
                return;
            }
            var hash = link.getAttribute('href');
            var target = hash && hash.charAt(0) === '#' ? document.getElementById(hash.slice(1)) : null;
            if (!target) {
                setOpen(false);
                return;
            }
            event.preventDefault();
            panel.classList.add('is-instant');
            setOpen(false);
            void panel.offsetHeight; // aplica el cierre antes de calcular el salto
            panel.classList.remove('is-instant');
            if (location.hash === hash) {
                target.scrollIntoView();
            } else {
                location.hash = hash;
            }
        });

        document.addEventListener('keydown', function (event) {
            if (event.key === 'Escape' && isOpen()) {
                setOpen(false);
                toggle.focus();
            }
        });

        desktopNav.addEventListener('change', function (event) {
            if (event.matches) {
                setOpen(false);
            }
        });
    })();

    // --- Encabezado fijo ----------------------------------------------------
    // El encabezado es sticky (ajustes 2026-11-30). Su altura (solo la barra, sin el panel del menú) va en
    // --site-header-height: la usa scroll-padding-top para que las anclas no queden debajo, y el seguimiento de
    // secciones para saber dónde empieza lo visible.
    var headerBar = document.querySelector('.site-header .site-nav');

    function headerHeight() {
        return headerBar ? headerBar.offsetHeight : 0;
    }

    (function initHeaderHeight() {
        if (!headerBar) {
            return;
        }
        function apply() {
            document.documentElement.style.setProperty('--site-header-height', headerHeight() + 'px');
        }
        apply();
        if ('ResizeObserver' in window) {
            new ResizeObserver(apply).observe(headerBar);
        } else {
            window.addEventListener('resize', apply);
        }
    })();

    // --- Sección actual en el menú ------------------------------------------
    // Las ligas del menú (barra y panel) que apuntan a una sección de esta página cambian de color mientras su sección
    // está en pantalla (.is-current y aria-current="location"). La actual es la última cuya parte de arriba ya pasó la
    // línea que está un 30 % debajo del encabezado y cuyo final todavía no la pasa; en el hero y en las secciones que
    // no están en el menú no se marca ninguna. En las páginas legales las ligas van a /#… y no aplica.
    (function initScrollSpy() {
        var links = Array.prototype.slice.call(document.querySelectorAll('.site-nav-link[href^="#"], .mobile-menu-link[href^="#"]'));
        var sections = [];
        links.forEach(function (link) {
            var section = document.getElementById(link.getAttribute('href').slice(1));
            if (section && sections.indexOf(section) < 0) {
                sections.push(section);
            }
        });
        if (!sections.length) {
            return;
        }

        var current = null;
        var frame = 0;

        function setCurrent(id) {
            if (id === current) {
                return;
            }
            current = id;
            links.forEach(function (link) {
                var on = id !== null && link.getAttribute('href') === '#' + id;
                link.classList.toggle('is-current', on);
                if (on) {
                    link.setAttribute('aria-current', 'location');
                } else {
                    link.removeAttribute('aria-current');
                }
            });
        }

        function update() {
            frame = 0;
            var line = headerHeight() + (window.innerHeight - headerHeight()) * 0.3;
            var found = null;
            sections.forEach(function (section) {
                var box = section.getBoundingClientRect();
                if (box.top <= line && box.bottom > line) {
                    found = section.id;
                }
            });
            // Al final de la página la última sección quizá no llegue a la línea (preguntas, cierre y pie son cortos).
            if (found === null && window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 2) {
                var last = sections[sections.length - 1];
                if (last.getBoundingClientRect().bottom > headerHeight()) {
                    found = last.id;
                }
            }
            setCurrent(found);
        }

        function schedule() {
            if (!frame) {
                frame = requestAnimationFrame(update);
            }
        }

        window.addEventListener('scroll', schedule, { passive: true });
        window.addEventListener('resize', schedule);
        update();
    })();

    // --- Aparecer al hacer scroll -------------------------------------------
    // [data-reveal] aparece solo; [data-reveal-stagger] hace aparecer a sus hijos escalonados (_landing-motion.scss).
    // El estado oculto solo existe con .reveal-ready en <html>, que se pone aquí: sin JS, sin IntersectionObserver o con
    // «reducir movimiento» todo se ve desde el inicio. Lo que ya está en pantalla al cargar se marca antes, así que no
    // parpadea ni se anima. Cada elemento aparece una sola vez.
    (function initReveal() {
        var targets = Array.prototype.slice.call(document.querySelectorAll('[data-reveal], [data-reveal-stagger]'));
        if (!targets.length || !('IntersectionObserver' in window) || reducedMotion.matches) {
            return;
        }

        targets.forEach(function (el) {
            if (el.getBoundingClientRect().top < window.innerHeight) {
                el.classList.add('is-revealed');
            }
        });
        document.documentElement.classList.add('reveal-ready');

        var observer = new IntersectionObserver(function (entries) {
            entries.forEach(function (entry) {
                if (!entry.isIntersecting) {
                    return;
                }
                entry.target.classList.add('is-revealed', 'is-revealing');
                observer.unobserve(entry.target);
            });
        }, { rootMargin: '0px 0px -10% 0px' });

        targets.forEach(function (el) {
            if (!el.classList.contains('is-revealed')) {
                observer.observe(el);
            }
        });
    })();

    // --- Video del hero --------------------------------------------------------
    // [data-hero-video] no lleva autoplay: corre solo mientras se ve en pantalla y la pestaña está visible. Con
    // «reducir movimiento» empieza quieto (queda el póster) y el botón [data-hero-video-toggle] lo puede arrancar.
    (function initHeroVideo() {
        var video = document.querySelector('[data-hero-video]');
        var toggle = document.querySelector('[data-hero-video-toggle]');
        if (!video || !toggle) {
            return;
        }

        var paused = reducedMotion.matches; // pausado por la persona (o por «reducir movimiento»)
        var inView = !('IntersectionObserver' in window);

        function sync() {
            toggle.classList.toggle('is-paused', paused);
            toggle.setAttribute('aria-label', paused ? 'Reproducir el video' : 'Pausar el video');
        }

        function update() {
            if (!paused && inView && !document.hidden) {
                if (video.paused) {
                    var playing = video.play();
                    if (playing && playing.catch) {
                        playing.catch(function (error) {
                            // AbortError: un pause() (salió de pantalla al deslizar) interrumpió la carga; se
                            // reanuda solo al volver. Cualquier otro (ahorro de datos o de batería, sin permiso): queda
                            // el póster y el botón ofrece reproducir.
                            if (error && error.name === 'AbortError') {
                                return;
                            }
                            paused = true;
                            sync();
                        });
                    }
                }
            } else if (!video.paused) {
                video.pause();
            }
            sync();
        }

        // Safari (WebKit) con loop: al llegar al final regresa al inicio y se queda en pausa (pause sin play), y el
        // botón seguía diciendo «Pausar». Si el video se detuvo solo cuando debía correr, se vuelve a arrancar.
        video.addEventListener('pause', function () {
            if (!paused && inView && !document.hidden) {
                update();
            }
        });

        toggle.hidden = false;
        toggle.addEventListener('click', function () {
            paused = !paused;
            update();
        });
        reducedMotion.addEventListener('change', function (event) {
            paused = event.matches;
            update();
        });
        document.addEventListener('visibilitychange', update);

        if ('IntersectionObserver' in window) {
            new IntersectionObserver(function (entries) {
                inView = entries[entries.length - 1].isIntersecting;
                update();
            }, { threshold: 0.25 }).observe(video);
        }
        update();
    })();

    // --- Carruseles -----------------------------------------------------------
    // [data-carousel] con su pista [data-carousel-track] y los puntos [data-carousel-dot="i"] que pinta el servidor.
    // data-carousel-autoplay="ms": avanza solo (pasos), únicamente mientras la pista se desplaza (celular), se ve en
    // pantalla y la pestaña está visible; nunca con «reducir movimiento». La barra del punto activo se llena en ese
    // tiempo (animación CSS que se reinicia en cada avance, al tocar un punto y al deslizar).
    document.querySelectorAll('[data-carousel]').forEach(function (root) {
        var track = root.querySelector('[data-carousel-track]');
        var dots = Array.prototype.slice.call(root.querySelectorAll('[data-carousel-dot]'));
        if (!track || track.children.length < 2) {
            return;
        }

        var items = track.children;
        var interval = parseInt(root.getAttribute('data-carousel-autoplay') || '0', 10);
        var active = 0;
        var timer = null;
        var inView = false;
        var scrollFrame = 0;

        if (interval > 0) {
            root.style.setProperty('--carousel-interval', interval + 'ms');
        }

        function scrolls() {
            return track.scrollWidth > track.clientWidth + 4;
        }

        function offsetOf(index) {
            return items[index].offsetLeft - items[0].offsetLeft;
        }

        function setActive(index) {
            active = index;
            dots.forEach(function (dot, i) {
                var on = i === index;
                dot.classList.toggle('is-active', on);
                dot.setAttribute('aria-current', on ? 'true' : 'false');
                if (!on) {
                    dot.classList.remove('is-running');
                }
            });
        }

        // Mientras el carrusel se desplaza solo (o por un punto), los índices intermedios no cuentan como deslizar.
        var target = null;
        var targetTimer = null;

        function go(index) {
            setActive(index);
            target = index;
            clearTimeout(targetTimer);
            targetTimer = setTimeout(function () { target = null; }, 1000);
            track.scrollTo({ left: offsetOf(index), behavior: reducedMotion.matches ? 'auto' : 'smooth' });
        }

        function canAutoplay() {
            return interval > 0 && !reducedMotion.matches && !document.hidden && inView && scrolls();
        }

        function stop() {
            clearTimeout(timer);
            timer = null;
            dots.forEach(function (dot) { dot.classList.remove('is-running'); });
        }

        // Empieza la cuenta (y la barra) desde cero en el punto activo.
        function restart() {
            stop();
            if (!canAutoplay()) {
                return;
            }
            var dot = dots[active];
            if (dot) {
                void dot.offsetWidth; // reinicia la animación de la barra
                dot.classList.add('is-running');
            }
            timer = setTimeout(function () {
                go((active + 1) % items.length);
                restart();
            }, interval);
        }

        // Deslizar con el dedo actualiza el punto; si cambió por el usuario, la cuenta vuelve a empezar.
        track.addEventListener('scroll', function () {
            cancelAnimationFrame(scrollFrame);
            scrollFrame = requestAnimationFrame(function () {
                var step = offsetOf(1);
                if (step <= 0) {
                    return;
                }
                var index = Math.max(0, Math.min(items.length - 1, Math.round(track.scrollLeft / step)));
                if (target !== null) {
                    if (index === target) {
                        target = null;
                        clearTimeout(targetTimer);
                    }
                    return;
                }
                if (index !== active) {
                    setActive(index);
                    restart();
                }
            });
        }, { passive: true });

        track.addEventListener('pointerdown', restart, { passive: true });

        dots.forEach(function (dot, i) {
            dot.addEventListener('click', function () {
                go(i);
                restart();
            });
        });

        if (interval > 0) {
            document.addEventListener('visibilitychange', restart);
            reducedMotion.addEventListener('change', restart);
            window.addEventListener('resize', function () {
                if (!scrolls()) {
                    stop();
                } else if (!timer) {
                    restart();
                }
            });

            if ('IntersectionObserver' in window) {
                new IntersectionObserver(function (entries) {
                    inView = entries[entries.length - 1].isIntersecting;
                    restart();
                }, { threshold: 0.5 }).observe(track);
            } else {
                inView = true;
                restart();
            }
        }
    });
})();
