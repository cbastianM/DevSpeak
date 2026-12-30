// Lo que solo puede hacerse desde el navegador: cuenta y datos (Firebase), voz y micrófono.
const SDK = 'https://www.gstatic.com/firebasejs/13.5.1';

let firebase, auth, db, red;
let pendientes = 0;

// ───── Cuenta y progreso ─────

export async function iniciar(red_) {
    red = red_;
    const [app, authSdk, store] = await Promise.all([
        import(`${SDK}/firebase-app.js`),
        import(`${SDK}/firebase-auth.js`),
        import(`${SDK}/firebase-firestore.js`)
    ]);
    firebase = { ...authSdk, ...store };

    // Firebase Hosting entrega aquí la configuración: así no hay claves en el repositorio.
    const respuesta = await fetch('/__/firebase/init.json');
    const proyecto = app.initializeApp(await respuesta.json());
    auth = firebase.getAuth(proyecto);
    db = firebase.getFirestore(proyecto);

    // Solo para pruebas en la propia máquina, con los emuladores de Firebase.
    if (location.hostname === 'localhost' && sessionStorage.getItem('emuladores')) {
        firebase.connectAuthEmulator(auth, 'http://localhost:9099', { disableWarnings: true });
        firebase.connectFirestoreEmulator(db, 'localhost', 8080);
    }

    window.addEventListener('beforeunload', e => { if (pendientes > 0) e.preventDefault(); });

    let anterior;
    firebase.onAuthStateChanged(auth, usuario => {
        // Al cambiar de cuenta se recarga, para no mezclar el progreso de dos personas.
        if (anterior && anterior !== usuario?.uid) { location.reload(); return; }
        anterior = usuario?.uid;
        red.invokeMethodAsync('AlCambiarUsuario',
            usuario ? { uid: usuario.uid, nombre: usuario.displayName ?? usuario.email ?? '' } : null);
    });
}

export async function entrar() {
    try {
        await firebase.signInWithPopup(auth, new firebase.GoogleAuthProvider());
        return null;
    } catch (error) {
        return error.code ?? String(error);
    }
}

export const salir = () => firebase.signOut(auth);

const miDocumento = () => firebase.doc(db, 'users', auth.currentUser.uid);

export async function cargar() {
    // Siempre del servidor: una copia vacía no debe sobrescribir el progreso guardado.
    const documento = await firebase.getDocFromServer(miDocumento());
    if (!documento.exists()) return null;
    const { progreso, repaso, inicio } = documento.data();
    return { progreso, repaso, inicio };
}

export async function guardar(datos) {
    pendientes++;
    try {
        await firebase.setDoc(miDocumento(), { ...datos, actualizado: firebase.serverTimestamp() });
    } finally {
        pendientes--;
    }
    return pendientes;
}

// ───── Escuchar ─────

// Solo voces en inglés, las que mejor suenan primero.
function inglesas() {
    const nota = v => (/natural/i.test(v.name) ? 4 : 0) + (/google/i.test(v.name) ? 2 : 0) + (/^en[-_]US/i.test(v.lang) ? 1 : 0);
    return speechSynthesis.getVoices().filter(v => /^en([-_]|$)/i.test(v.lang)).sort((a, b) => nota(b) - nota(a));
}

const lista = () => inglesas().map(v => ({ id: v.voiceURI, nombre: `${v.name} (${v.lang})` }));

export function voces(destino) {
    if (!('speechSynthesis' in window)) return [];

    // Las voces pueden llegar tarde y en varias tandas: se avisa cada vez que cambian.
    speechSynthesis.addEventListener('voiceschanged', () => destino.invokeMethodAsync('AlCambiarVoces', lista()));
    return lista();
}

let frase; // se guarda para que Chrome no la descarte antes de avisar que terminó

export function hablar(texto, voz, velocidad) {
    return new Promise((listo, fallo) => {
        const disponibles = inglesas();
        const elegida = disponibles.find(v => v.voiceURI === voz) ?? disponibles[0];

        // Mejor no leer que leer inglés con una voz de otro idioma.
        if (!elegida && speechSynthesis.getVoices().length) return fallo('sin-voz-inglesa');

        frase = new SpeechSynthesisUtterance(texto);
        frase.lang = 'en-US';
        if (elegida) { frase.voice = elegida; frase.lang = elegida.lang; }
        frase.rate = velocidad;
        frase.onend = () => listo();
        frase.onerror = e => ['canceled', 'interrupted'].includes(e.error) ? listo() : fallo(e.error);
        speechSynthesis.speak(frase);
    });
}

export const callar = () => window.speechSynthesis?.cancel();

// ───── Grabar ─────

const Reconocedor = () => window.SpeechRecognition || window.webkitSpeechRecognition;
const esAndroid = () => /android/i.test(navigator.userAgent);
const esMovil = () => /android|iphone|ipad|mobile/i.test(navigator.userAgent);

export const puedeReconocer = () => !!Reconocedor();

let grabacion; // la grabación en curso
let audio;     // la última, para «Mi grabación»

export async function grabar(destino) {
    const g = { activa: true, frases: [], provisional: '' };
    grabacion = g;

    // En el móvil el micrófono no se puede compartir, así que no se guarda el audio.
    if (!esMovil() && window.MediaRecorder) {
        try {
            const flujo = await navigator.mediaDevices.getUserMedia({ audio: true });
            const trozos = [];
            g.grabadora = new MediaRecorder(flujo);
            g.grabadora.ondataavailable = e => trozos.push(e.data);
            g.grabadora.onstop = () => {
                flujo.getTracks().forEach(t => t.stop());
                if (audio) URL.revokeObjectURL(audio);
                audio = URL.createObjectURL(new Blob(trozos, { type: g.grabadora.mimeType }));
            };
            g.grabadora.start();
        } catch {
            // Sin audio guardado; el reconocedor avisará si no hay micrófono.
        }
    }

    const r = new (Reconocedor())();
    g.reconocedor = r;
    r.lang = 'en-US';
    r.interimResults = true;
    r.continuous = !esAndroid(); // Chrome para Android repite palabras en modo continuo

    r.onresult = e => {
        let provisional = '';
        for (let i = e.resultIndex; i < e.results.length; i++) {
            const { transcript, confidence } = e.results[i][0];
            if (e.results[i].isFinal) g.frases.push({ texto: transcript, confianza: confidence || 1 });
            else provisional += ' ' + transcript;
        }
        g.provisional = provisional;
        if (g.activa) destino.invokeMethodAsync('AlOir', g.frases, provisional);
    };

    r.onerror = e => {
        if (e.error === 'no-speech' || e.error === 'aborted') return;
        g.activa = false;
        g.error = e.error;
        destino.invokeMethodAsync('AlFallarGrabacion', e.error);
    };

    // El navegador corta tras un silencio: mientras no se pulse Detener, se sigue escuchando.
    r.onend = () => {
        if (g.activa) {
            try { r.start(); return; } catch { /* se cierra abajo */ }
        }
        g.alTerminar?.();
    };

    try {
        r.start();
    } catch (error) {
        g.activa = false;
        g.grabadora?.stop();
        throw error;
    }
}

export async function detener() {
    const g = grabacion;
    if (!g) return [];
    grabacion = null;
    const seguia = g.activa;
    g.activa = false;

    if (seguia) {
        await new Promise(listo => {
            g.alTerminar = listo;
            g.reconocedor.stop();
            setTimeout(listo, 4000);
        });
    }

    if (g.grabadora?.state === 'recording') {
        await new Promise(listo => {
            g.grabadora.addEventListener('stop', listo, { once: true });
            g.grabadora.stop();
        });
    }

    // Lo que no llegó a confirmarse también cuenta.
    const pendiente = g.provisional.trim();
    return pendiente && !g.frases.some(f => f.texto.includes(pendiente))
        ? [...g.frases, { texto: pendiente, confianza: 1 }]
        : g.frases;
}

export const hayGrabacion = () => !!audio;
export const reproducir = () => { if (audio) new Audio(audio).play(); };

// ───── Texto ─────

// Qué se ha seleccionado o pulsado dentro de un texto, en posiciones de caracteres.
export function posicion(id, x, y) {
    const caja = document.getElementById(id);
    if (!caja) return null;
    const hasta = (nodo, desplazamiento) => {
        const rango = document.createRange();
        rango.setStart(caja, 0);
        rango.setEnd(nodo, desplazamiento);
        return rango.toString().length;
    };

    const seleccion = getSelection();
    if (seleccion.rangeCount && !seleccion.isCollapsed) {
        const r = seleccion.getRangeAt(0);
        if (caja.contains(r.startContainer) && caja.contains(r.endContainer)) {
            const inicio = hasta(r.startContainer, r.startOffset);
            return { inicio, longitud: hasta(r.endContainer, r.endOffset) - inicio };
        }
    }

    let nodo, desplazamiento;
    if (document.caretPositionFromPoint) {
        const c = document.caretPositionFromPoint(x, y);
        nodo = c?.offsetNode; desplazamiento = c?.offset;
    } else {
        const c = document.caretRangeFromPoint?.(x, y);
        nodo = c?.startContainer; desplazamiento = c?.startOffset;
    }
    return nodo && caja.contains(nodo) ? { inicio: hasta(nodo, desplazamiento), longitud: 0 } : null;
}

export const confirmar = mensaje => confirm(mensaje);
