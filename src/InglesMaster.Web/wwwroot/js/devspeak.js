// Lo que solo puede hacerse desde el navegador: cuenta, datos, voz y micrófono.
// La cuenta y el progreso están en la base de datos común de GeoPractica (el portal del curso).
import { initializeApp } from 'https://www.gstatic.com/firebasejs/13.0.0/firebase-app.js';
import {
    GoogleAuthProvider, getAuth, onAuthStateChanged, signInWithPopup, signOut
} from 'https://www.gstatic.com/firebasejs/13.0.0/firebase-auth.js';
import {
    collection, doc, getDoc, getDocFromServer, getFirestore, increment, serverTimestamp,
    setDoc, writeBatch
} from 'https://www.gstatic.com/firebasejs/13.0.0/firebase-firestore.js';
import { createActivityTracker, createEventLogger } from 'https://geopractica-geo2-26.web.app/hub/tracker-core.js';

// Configuración pública del portal. No es secreta: las reglas de seguridad son lo que protege los datos.
const CONFIG = {
    apiKey: 'AIzaSyA99qI6tfmJUNZ_VhG65GQqz6Mj91uEcXU',
    authDomain: 'geopractica-geo2-26.firebaseapp.com',
    projectId: 'geopractica-geo2-26',
    storageBucket: 'geopractica-geo2-26.firebasestorage.app',
    messagingSenderId: '209654786950',
    appId: '1:209654786950:web:df1497ae688a652ff65a07'
};
const CURSO = 'geotecnia-banco-parcial-2';
const APP_ID = 'devspeak'; // debe existir en el Catálogo del portal para registrar tiempo

let auth, db, red;
let inscrito = false;
let pendientes = 0;

// ───── Cuenta y progreso ─────

export async function iniciar(red_) {
    red = red_;
    const proyecto = initializeApp(CONFIG);
    auth = getAuth(proyecto);
    db = getFirestore(proyecto);

    window.addEventListener('beforeunload', e => { if (pendientes > 0) e.preventDefault(); });

    let anterior;
    onAuthStateChanged(auth, async usuario => {
        // Al cambiar de cuenta se recarga, para no mezclar el progreso de dos personas.
        if (anterior && anterior !== usuario?.uid) { location.reload(); return; }
        anterior = usuario?.uid;
        if (usuario) await inscribir(usuario);
        red.invokeMethodAsync('AlCambiarUsuario',
            usuario ? { uid: usuario.uid, nombre: usuario.displayName ?? usuario.email ?? '' } : null);
    });
}

// Igual que en GeoPractica: si el curso admite inscripciones, la cuenta entra como estudiante.
async function inscribir(usuario) {
    const miembro = doc(db, 'courses', CURSO, 'members', usuario.uid);
    try {
        if (!(await getDoc(miembro)).exists()) {
            await setDoc(miembro, {
                uid: usuario.uid,
                email: usuario.email || '',
                displayName: usuario.displayName || usuario.email || 'Estudiante',
                role: 'student',
                joinedAt: serverTimestamp()
            });
        }
        inscrito = true;
    } catch {
        inscrito = false; // cargar() lo explicará a la persona
        return;
    }
    medir();
}

// Tiempo de uso y acciones, con el mismo medidor que usan las apps de GeoPractica.
function medir() {
    const uid = () => (inscrito ? auth.currentUser?.uid ?? null : null);

    const tiempo = createActivityTracker({
        appId: APP_ID,
        getUid: uid,
        saveSeconds: (u, app, dia, segundos) => setDoc(
            doc(db, 'courses', CURSO, 'activity', `${u}_${app}_${dia}`),
            { uid: u, courseId: CURSO, appId: app, day: dia, seconds: increment(segundos), updatedAt: serverTimestamp() },
            { merge: true }
        )
    });

    const acciones = createEventLogger({
        appId: APP_ID,
        getUid: uid,
        saveEvents: async (u, app, lista) => {
            const lote = writeBatch(db);
            for (const evento of lista) {
                lote.set(doc(collection(db, 'courses', CURSO, 'events')), {
                    uid: u, courseId: CURSO, appId: app, type: evento.type, target: evento.target, at: serverTimestamp()
                });
            }
            await lote.commit();
        }
    });

    tiempo.start();
    acciones.start();
    acciones.log('sesion_inicio');
    acciones.log('app_abierta');
    window.addEventListener('pagehide', () => acciones.log('sesion_fin'));
}

export async function entrar() {
    try {
        await signInWithPopup(auth, new GoogleAuthProvider());
        return null;
    } catch (error) {
        return error.code ?? String(error);
    }
}

export const salir = () => signOut(auth);

const miDocumento = () => doc(db, 'courses', CURSO, 'devspeak', auth.currentUser.uid);

export async function cargar() {
    if (!inscrito) throw new Error('sin-inscripcion');
    try {
        // Siempre del servidor: una copia vacía no debe sobrescribir el progreso guardado.
        const documento = await getDocFromServer(miDocumento());
        if (!documento.exists()) return null;
        const { progreso, repaso, inicio } = documento.data();
        return { progreso, repaso, inicio };
    } catch (error) {
        if (error.code === 'permission-denied') throw new Error('sin-inscripcion');
        throw error;
    }
}

export async function guardar(datos) {
    pendientes++;
    try {
        await setDoc(miDocumento(), { ...datos, actualizado: serverTimestamp() });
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
