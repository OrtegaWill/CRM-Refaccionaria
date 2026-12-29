import { TestBed, type ComponentFixture } from '@angular/core/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
import { vi } from 'vitest';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { CancelacionDeLaOrden } from './cancelacion';
import { EjecucionDeLaOrden } from './ejecucion';

// IT-824 (SPEC-TAL-003 §6.1 punto 4 y SPEC-TAL-004 §6.1 punto 9; diseno-interfaz.md §7 y §9; NFR-USA-01). Patrón de
// IT-795, IT-816, IT-817 e IT-818. Equivalencia (no verificación directa): jsdom no simula Enter sobre un botón
// nativo. (a) «abre con Enter» queda garantizado por ser un BUTTON nativo (prueba de tagName); el envío se dispara
// con el evento submit, que es lo que hace el navegador al pulsar Enter. El orden de Tab se verifica como orden del
// DOM, no con Tab simulado. Los formularios de Taller son en línea (no hay panel ni diálogo): el «contenedor» es el
// propio formulario y Esc lo cierra devolviendo el foco al botón que lo abrió. La cancelación de la orden se muestra
// siempre (sin botón que la abra): solo se prueban el orden de Tab, axe y el envío único.
// Literales de URL copiados de `RutasDeTaller`, no de los tipos de la aplicación (L4). Datos ficticios.

const BASE = `${TAL}/ordenes/o-1`;
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';
const TODOS = ['tal.presupuesto.elaborar', 'tal.actividad.registrar', 'tal.asignacion.administrar'];

const LINEA = {
  lineaId: 'l-mo',
  numero: 2,
  tipo: 'manoObra',
  codigo: 'MO-FRENOS',
  descripcion: 'Ajuste de frenos',
  unidadMedida: 'SERV',
  almacenId: null,
  estado: 'autorizada',
  presupuestada: 1,
  autorizada: 1,
  reservada: 0,
  porSurtir: 0,
  entregada: 0,
  consumida: 0,
  devuelta: 0,
  noRequerida: 0,
  cobrada: 0,
  sustituyeAId: null,
  sustitutas: [],
};
const ACTIVIDAD = {
  id: 'a-1',
  ordenId: 'o-1',
  lineaId: 'l-mo',
  clase: 'trabajo',
  descripcion: 'Cambiar balatas',
  tecnico: { id: 't-1', nombre: 'Técnico Ficticio' },
  estado: 'pausada',
  tiempoEstimadoMin: 60,
  minutosReales: 45,
  tramos: [
    {
      id: 'tr-1',
      inicio: '2026-12-10T16:00:00Z',
      fin: '2026-12-10T16:45:00Z',
      motivoPausa: 'Comida',
      corregido: null,
      version: 3,
    },
  ],
  version: 4,
};

interface Montaje {
  f: ComponentFixture<unknown>;
  ctl: HttpTestingController;
  el: HTMLElement;
}

async function montarEjecucion(): Promise<Montaje> {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal('tal.orden.consultar', ...TODOS));
  const f = TestBed.createComponent(EjecucionDeLaOrden);
  f.componentRef.setInput('orden', {
    ...ORDEN,
    estado: 'enProceso',
    acciones: ['cancelarLinea', 'registrarActividad'],
    version: 5,
  });
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${BASE}/lineas`).flush({ elementos: [LINEA] });
  ctl.expectOne(`${BASE}/actividades`).flush({ elementos: [ACTIVIDAD] });
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function montarCancelacion(): Promise<Montaje> {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal('tal.orden.consultar', 'tal.orden.cancelar'));
  const f = TestBed.createComponent(CancelacionDeLaOrden);
  f.componentRef.setInput('orden', { ...ORDEN, estado: 'autorizada', version: 5 });
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

interface Caso {
  nombre: string;
  montar(): Promise<Montaje>;
  /** Selector del formulario. */
  formulario: string;
  /** Selector del botón que lo abre (y recibe el foco al cerrar con Esc). Sin él, el formulario ya está a la vista. */
  abridor?: string;
  /** Captura lo mínimo para que el envío salga. */
  llenar(m: Montaje): Promise<void>;
  escritura: { metodo: string; url: string };
  verificar(cuerpo: Record<string, unknown>): void;
  respuesta: object;
}

const poner = async (m: Montaje, selector: string, valor: string) => {
  escribir(m.el.querySelector(selector), valor);
  await asentar(m.f);
};

const CASOS: Caso[] = [
  {
    nombre: 'cancelar línea de mano de obra',
    montar: montarEjecucion,
    formulario: '[data-form-linea]',
    abridor: '[data-cancelar-linea]',
    llenar: (m) => poner(m, '[data-form-linea] [data-motivo]', 'El cliente ya no la quiere'),
    escritura: { metodo: 'POST', url: `${BASE}/lineas/l-mo/cancelar` },
    // M3: la cancelación debe mandar la versión de la orden que leyó.
    verificar: (c) => expect(c).toEqual({ motivo: 'El cliente ya no la quiere', version: 5 }),
    respuesta: {
      lineaId: 'l-mo',
      estado: 'cancelada',
      motivo: 'x',
      estadoOrden: 'enProceso',
      version: 6,
    },
  },
  {
    nombre: 'cancelar actividad',
    montar: montarEjecucion,
    formulario: '[data-form-actividad]',
    abridor: '[data-cancelar-actividad]',
    llenar: (m) => poner(m, '[data-form-actividad] [data-motivo]', 'Se duplicó'),
    escritura: { metodo: 'POST', url: `${BASE}/actividades/a-1/cancelar` },
    verificar: (c) => expect(c).toEqual({ motivo: 'Se duplicó' }),
    respuesta: { ...ACTIVIDAD, estado: 'cancelada', version: 5 },
  },
  {
    nombre: 'corregir tramo',
    montar: montarEjecucion,
    formulario: '[data-form-tramo]',
    abridor: '[data-corregir-tramo]',
    async llenar(m) {
      await poner(m, '[data-inicio]', '2026-12-10T10:00');
      await poner(m, '[data-fin]', '2026-12-10T11:30');
      await poner(m, '[data-form-tramo] [data-motivo]', 'Se olvidó pausar');
    },
    escritura: { metodo: 'POST', url: `${BASE}/actividades/a-1/tramos/tr-1/corregir` },
    verificar: (c) =>
      expect(c).toEqual({
        inicio: new Date(2026, 11, 10, 10, 0).toISOString(),
        fin: new Date(2026, 11, 10, 11, 30).toISOString(),
        motivo: 'Se olvidó pausar',
        version: 3,
      }),
    respuesta: { ...ACTIVIDAD, version: 5 },
  },
  {
    nombre: 'cancelar la orden',
    montar: montarCancelacion,
    formulario: '[data-formulario-cancelacion]',
    llenar: (m) => poner(m, '[data-motivo]', 'El cliente desistió'),
    escritura: { metodo: 'POST', url: `${BASE}/cancelar` },
    verificar: (c) => expect(c).toEqual({ motivo: 'El cliente desistió', version: 5 }),
    respuesta: { ...ORDEN, estado: 'cancelada', version: 6 },
  },
];

const forma = (m: Montaje, c: Caso) => m.el.querySelector(c.formulario) as HTMLFormElement;
const enviarComoEnter = (form: HTMLFormElement) =>
  form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
const sinEscritura = (ctl: HttpTestingController) =>
  ctl.expectNone((r) => r.method === 'POST' || r.method === 'PUT');
const cancelarResto = (m: Montaje) =>
  m.ctl.match(() => true).forEach((r) => r.error(new ErrorEvent('cancelada-por-prueba')));
/** Relecturas de la lista que el componente pide al resolver una escritura: se responden vacías. */
const responderRelecturas = async (m: Montaje) => {
  m.ctl
    .match((r) => r.method === 'GET' && r.url === `${BASE}/lineas`)
    .forEach((r) => r.flush({ elementos: [] }));
  m.ctl
    .match((r) => r.method === 'GET' && r.url === `${BASE}/actividades`)
    .forEach((r) => r.flush({ elementos: [] }));
  await asentar(m.f);
};

describe('IT-824: teclado completo en los formularios de Taller (diseno-interfaz.md §9; NFR-USA-01)', () => {
  // En Windows el CDK devuelve el foco más tarde: la prueba tiene más margen que la espera por el foco.
  vi.setConfig({ testTimeout: 20000 });
  let vigente: Montaje | null = null;
  const montar = async (c: Caso) => (vigente = await c.montar());
  afterEach(() => {
    // verify() primero: que nada haya quedado sin responder es parte de lo que se comprueba.
    const m = vigente;
    vigente = null;
    try {
      m?.ctl.verify();
    } finally {
      if (m) cancelarResto(m);
      vi.restoreAllMocks();
      limpiar();
    }
  });

  for (const c of CASOS) {
    it(`${c.nombre}: botón que abre nativo (BUTTON), sin tabindex positivo, envío último de su acción en orden de Tab y sin hallazgos de axe`, async () => {
      const m = await montar(c);
      if (c.abridor) {
        const abridor = m.el.querySelector(c.abridor) as HTMLElement;
        expect(abridor, 'no hay botón que abra el formulario').not.toBeNull();
        // (b) el botón que abre es un control nativo: un div con (click) no entra en el orden de Tab.
        expect(abridor.tagName, 'el botón que abre debe ser un BUTTON').toBe('BUTTON');
        abridor.focus();
        abridor.click();
        await asentar(m.f);
      }
      const form = forma(m, c);
      expect(form, 'el formulario no se abrió').not.toBeNull();
      const controles = Array.from(form.querySelectorAll<HTMLElement>(FOCALIZABLES));
      expect(controles.length).toBeGreaterThan(1);
      expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
      expect(form.querySelector('[onclick]')).toBeNull();
      const envio = form.querySelector('button[type="submit"]') as HTMLButtonElement | null;
      expect(envio, 'el formulario no tiene botón de envío').not.toBeNull();
      // El envío cierra la fila de acciones: solo puede seguirle el botón de salida («No cancelar», «No corregir»).
      const ordenTab = controles.filter((x) => x.tagName !== 'DIV');
      const alFinal = ordenTab.slice(ordenTab.indexOf(envio!) + 1);
      expect(
        alFinal.every(
          (x) => x.hasAttribute('data-no') || x.hasAttribute('data-cerrar-cancelacion'),
        ),
      ).toBe(true);
      expect(await violacionesAxe(m.el)).toEqual([]);
    });

    if (c.abridor) {
      it(`${c.nombre}: Esc cierra sin petición de escritura y devuelve el foco a quien lo abrió`, async () => {
        const m = await montar(c);
        const abridor = m.el.querySelector(c.abridor!) as HTMLElement;
        abridor.focus();
        abridor.click();
        await asentar(m.f);
        forma(m, c).dispatchEvent(
          new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }),
        );
        await asentar(m.f);
        expect(forma(m, c)).toBeNull();
        expect(abridor.isConnected, 'el botón que abrió ya no está en la página').toBe(true);
        sinEscritura(m.ctl);
        // El foco vuelve en una tarea posterior; se espera por el estado, con tope menor al de la prueba.
        await vi.waitFor(
          () => expect(m.el.contains(document.activeElement), 'el foco no volvió').toBe(true),
          { timeout: 10000 },
        );
        await vi.waitFor(
          () =>
            expect(document.activeElement?.getAttribute('data-abre')).toBe(
              abridor.getAttribute('data-abre'),
            ),
          { timeout: 10000 },
        );
      });
    }

    it(`${c.nombre}: Enter dos veces (evento submit) produce una sola escritura con Idempotency-Key y lo capturado`, async () => {
      const m = await montar(c);
      if (c.abridor) {
        (m.el.querySelector(c.abridor) as HTMLElement).click();
        await asentar(m.f);
      }
      await c.llenar(m);
      // M4: la segunda pulsación no debe producir otra petición.
      enviarComoEnter(forma(m, c));
      enviarComoEnter(forma(m, c));
      await asentar(m.f);
      const q = m.ctl.expectOne(
        (r) => r.method === c.escritura.metodo && r.url === c.escritura.url,
      );
      c.verificar(q.request.body as Record<string, unknown>);
      expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
      q.flush(c.respuesta);
      await asentar(m.f);
      await responderRelecturas(m);
      await asentar(m.f);
      await responderRelecturas(m);
    });
  }
});
