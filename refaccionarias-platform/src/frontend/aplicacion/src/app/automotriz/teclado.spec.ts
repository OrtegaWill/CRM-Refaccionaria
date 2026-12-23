import { WritableSignal } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
import { INTERVALO_AVANCE_MS } from '../catalogo/importacion';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  componenteDe,
  configurar,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import {
  APLICACION_A,
  AUT,
  CRUCE_A,
  MARCA_A,
  VERSION_A,
  configurarAut,
  peticion,
} from '../../pruebas/aut';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Aplicaciones } from './aplicaciones';
import { ReferenciasCruzadas } from './referencias-cruzadas';
import { Versiones } from './versiones';

// IT-818 (SPEC-AUT-001 §5.1 y §8; diseno-interfaz.md §7 y §9; NFR-USA-01). Patrón de IT-795 e IT-816.
// Equivalencia (no verificación directa): jsdom no simula Enter sobre un botón nativo. (a) «abre con Enter» queda
// garantizado por ser un BUTTON nativo (prueba de tagName); el envío se dispara con el evento submit, que es lo que
// hace el navegador al pulsar Enter. El orden de Tab se verifica como orden del DOM, no con Tab simulado.
// Datos ficticios. Cada prueba responde o cancela lo que deja pendiente.

const PANEL = '.ui-panel-lateral';
const DIALOGO = '.ui-dialogo';
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), [role="combobox"], [tabindex]:not([tabindex="-1"])';

interface Montaje {
  f: ComponentFixture<unknown>;
  ctl: HttpTestingController;
  el: HTMLElement;
}

const enviarComoEnter = (form: HTMLFormElement) =>
  form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));

/** Cancela lo que quedó pendiente al terminar la prueba: ninguna petición se queda sin responder. */
function cancelarResto(m: Montaje) {
  m.ctl.match(() => true).forEach((r) => r.error(new ErrorEvent('cancelada-por-prueba')));
}

const sinEscritura = (ctl: HttpTestingController) =>
  ctl.expectNone((r) => r.method === 'POST' || r.method === 'PUT');

async function montarAplicaciones(): Promise<Montaje> {
  const ctl = configurarAut();
  await conSesion(ctl, permisos('aut.compatibilidad.revisar'));
  const f = TestBed.createComponent(Aplicaciones);
  f.detectChanges();
  await asentar(f);
  (f.componentInstance as unknown as { conceptoId: WritableSignal<string> }).conceptoId.set('k-1');
  await asentar(f);
  peticion(ctl, 'aplicaciones', { conceptoId: 'k-1', revisada: 'false', estado: 'vigente' }).flush(
    pagina([APLICACION_A]),
  );
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function montarReferencias(): Promise<Montaje> {
  const ctl = configurarAut();
  await conSesion(ctl, permisos('aut.compatibilidad.revisar'));
  const f = TestBed.createComponent(ReferenciasCruzadas);
  f.detectChanges();
  peticion(ctl, 'referencias-cruzadas', { pagina: '1', tamano: '50', estado: 'vigente' }).flush(
    pagina([CRUCE_A]),
  );
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function montarVersiones(): Promise<Montaje> {
  const ctl = configurar([], {}, [{ provide: INTERVALO_AVANCE_MS, useValue: 5 }]);
  await conSesion(ctl, permisos('aut.catalogo.importar'));
  const f = TestBed.createComponent(Versiones);
  f.detectChanges();
  peticion(ctl, 'versiones', { pagina: '1', tamano: '50' }).flush(pagina([VERSION_A]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

interface Caso {
  nombre: string;
  /** Selector de la superposición: panel lateral o diálogo. */
  capa: string;
  montar(): Promise<Montaje>;
  /** Botón que abre el formulario: recibe el foco al cerrar. */
  abridor(m: Montaje): HTMLElement;
  /** Abre el formulario, respondiendo lo que pida al abrirse. */
  abrir(m: Montaje): Promise<void>;
  /** Captura lo mínimo para que el envío salga. Sin esto, el caso no escribe (diálogo de vehículo). */
  llenar?(m: Montaje): Promise<void>;
  escritura?: { metodo: string; url: string };
  verificar?(cuerpo: Record<string, unknown>): void;
  respuesta?: object;
}

const superposicion = (c: Caso) => document.querySelector(c.capa) as HTMLElement;
const formulario = (c: Caso) => superposicion(c).querySelector('form') as HTMLFormElement;

const abrirSimple = (nombre: string) =>
  async function (this: Caso, m: Montaje) {
    this.abridor(m).click();
    await asentar(m.f);
    void nombre;
  };

const CASOS: Caso[] = [
  {
    nombre: 'aplicación nueva',
    capa: PANEL,
    montar: montarAplicaciones,
    abridor: (m) => boton(m.el, 'Nueva aplicación') as HTMLElement,
    abrir: abrirSimple('aplicación nueva'),
    async llenar(m) {
      const form = componenteDe<Record<string, { set(v: unknown): void }>>(
        document.querySelector(`${PANEL} app-aplicacion-formulario`) as Element,
      );
      form['parteId'].set('p-1');
      form['vehiculo'].set({
        configuracionId: 'cf-1',
        marca: 'Marca de prueba',
        modelo: 'Modelo de prueba',
        anio: 2020,
        motor: null,
      });
      form['posicion'].set('delantera');
      form['lado'].set('ambos');
      escribir(campoPorEtiqueta(document.querySelector(PANEL) as HTMLElement, 'Fuente'), 'Fuente X');
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: `${AUT}/aplicaciones` },
    verificar: (c) =>
      expect(c).toEqual({
        parteReferenciaId: 'p-1',
        configuracionId: 'cf-1',
        posicion: 'delantera',
        lado: 'ambos',
        fuente: 'Fuente X',
      }),
    respuesta: APLICACION_A,
  },
  {
    nombre: 'aplicación editada',
    capa: PANEL,
    montar: montarAplicaciones,
    abridor: (m) => boton(m.el, 'Editar la aplicación de PRUEBA-0001') as HTMLElement,
    abrir: abrirSimple('aplicación editada'),
    async llenar(m) {
      escribir(campoPorEtiqueta(document.querySelector(PANEL) as HTMLElement, 'Nota'), 'Nota nueva');
      await asentar(m.f);
    },
    escritura: { metodo: 'PUT', url: `${AUT}/aplicaciones/ap-1` },
    // M3: la edición debe mandar la versión que leyó.
    verificar: (c) => expect(c).toEqual({ nota: 'Nota nueva', version: APLICACION_A.version }),
    respuesta: { ...APLICACION_A, nota: 'Nota nueva', version: 4 },
  },
  {
    nombre: 'referencia nueva',
    capa: PANEL,
    montar: montarReferencias,
    abridor: (m) => boton(m.el, 'Nueva referencia') as HTMLElement,
    abrir: abrirSimple('referencia nueva'),
    async llenar(m) {
      const p = document.querySelector(PANEL) as HTMLElement;
      escribir(campoPorEtiqueta(p, 'Número de origen'), 'AB-1');
      escribir(campoPorEtiqueta(p, 'Número de destino'), 'CD-2');
      escribir(campoPorEtiqueta(p, 'Fuente'), 'Fuente X');
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: `${AUT}/referencias-cruzadas` },
    verificar: (c) =>
      expect(c).toEqual({
        numeroOrigen: 'AB-1',
        numeroDestino: 'CD-2',
        tipo: 'equivalente',
        fuente: 'Fuente X',
      }),
    respuesta: CRUCE_A,
  },
  {
    nombre: 'referencia editada',
    capa: PANEL,
    montar: montarReferencias,
    abridor: (m) => boton(m.el, 'Editar la referencia ORIG-001 y DEST-002') as HTMLElement,
    abrir: abrirSimple('referencia editada'),
    async llenar(m) {
      escribir(campoPorEtiqueta(document.querySelector(PANEL) as HTMLElement, 'Nota'), 'Nota nueva');
      await asentar(m.f);
    },
    escritura: { metodo: 'PUT', url: `${AUT}/referencias-cruzadas/rc-1` },
    verificar: (c) => expect(c).toEqual({ nota: 'Nota nueva', version: CRUCE_A.version }),
    respuesta: CRUCE_A,
  },
  {
    nombre: 'descarte de versión',
    capa: DIALOGO,
    montar: montarVersiones,
    abridor: (m) => boton(m.el, 'Descartar la versión 3') as HTMLElement,
    abrir: abrirSimple('descarte de versión'),
    async llenar(m) {
      escribir(
        campoPorEtiqueta(document.querySelector(DIALOGO) as HTMLElement, 'Motivo'),
        'Archivo equivocado',
      );
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: `${AUT}/versiones/v-1/descartar` },
    verificar: (c) =>
      expect(c).toEqual({ motivo: 'Archivo equivocado', version: VERSION_A.version }),
    respuesta: { ...VERSION_A, estado: 'descartada' },
  },
  {
    nombre: 'diálogo de vehículo',
    capa: DIALOGO,
    montar: montarAplicaciones,
    abridor: (m) => boton(m.el, 'Elegir vehículo') as HTMLElement,
    async abrir(m) {
      this.abridor(m).click();
      await asentar(m.f);
      peticion(m.ctl, 'vehiculos/marcas').flush(pagina([MARCA_A], 200));
      await asentar(m.f);
    },
  },
];

describe('IT-818: teclado completo en formularios y diálogos de Automotriz (diseno-interfaz.md §9; NFR-USA-01)', () => {
  let restaurar: () => void;
  let vigente: Montaje | null = null;
  const montar = async (c: Caso) => (vigente = await c.montar());
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    // Ninguna petición queda sin responder, aunque una aserción haya fallado antes.
    if (vigente) {
      cancelarResto(vigente);
      vigente.ctl.verify();
      vigente = null;
    }
    vi.restoreAllMocks();
    limpiar();
    restaurar();
  });

  for (const c of CASOS) {
    it(`${c.nombre}: botón que abre nativo (BUTTON), sin tabindex positivo, último control en orden de Tab (orden del DOM) y sin hallazgos de axe`, async () => {
      const m = await montar(c);
      const abridor = c.abridor(m);
      expect(abridor).not.toBeNull();
      // (b) el botón que abre es un control nativo: un div con (click) no entra en el orden de Tab.
      expect(abridor.tagName, 'el botón que abre debe ser un BUTTON').toBe('BUTTON');
      abridor.focus();
      await c.abrir(m);
      const p = superposicion(c);
      expect(p).not.toBeNull();
      const controles = Array.from(p.querySelectorAll<HTMLElement>(FOCALIZABLES));
      expect(controles.length).toBeGreaterThan(1);
      expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
      expect(p.querySelector('[onclick]')).toBeNull();
      // El envío (o, sin envío, Cancelar) es el último control en orden de Tab; el contenedor (div con tabindex) no cuenta.
      const ultimo =
        (p.querySelector('form button[type="submit"]') as HTMLButtonElement | null) ??
        boton(p, 'Cancelar');
      expect(ultimo).not.toBeNull();
      const ordenTab = controles.filter((x) => x.tagName !== 'DIV');
      expect(ordenTab[ordenTab.length - 1]).toBe(ultimo);
      expect(await violacionesAxe(p)).toEqual([]);
      cancelarResto(m);
    });

    it(`${c.nombre}: Esc cierra sin petición y devuelve el foco a quien lo abrió`, async () => {
      const m = await montar(c);
      const abridor = c.abridor(m);
      abridor.focus();
      await c.abrir(m);
      superposicion(c).dispatchEvent(
        new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
      );
      await asentar(m.f);
      expect(superposicion(c)).toBeNull();
      expect(abridor.isConnected, 'el botón que abrió ya no está en la página').toBe(true);
      expect(document.activeElement).toBe(abridor);
      sinEscritura(m.ctl);
      cancelarResto(m);
    });

    const { llenar, escritura } = c;
    if (llenar && escritura)
      it(`${c.nombre}: Enter dos veces (evento submit) produce una sola escritura con Idempotency-Key y lo capturado`, async () => {
        const m = await montar(c);
        await c.abrir(m);
        await llenar.call(c, m);
        // M4: la segunda pulsación no debe producir otra petición.
        enviarComoEnter(formulario(c));
        enviarComoEnter(formulario(c));
        await asentar(m.f);
        const q = m.ctl.expectOne((r) => r.method === escritura.metodo && r.url === escritura.url);
        c.verificar?.(q.request.body as Record<string, unknown>);
        expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
        q.flush(c.respuesta ?? {});
        await asentar(m.f);
        cancelarResto(m);
      });
  }
});
