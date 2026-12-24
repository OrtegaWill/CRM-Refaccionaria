import { TestBed, type ComponentFixture } from '@angular/core/testing';
import type { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { vi } from 'vitest';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { ANA } from '../../pruebas/ter-cat';
import { CRM, PENDIENTES, TAREA, configurarCrm, pag, permisosCrm } from './ayudas-de-prueba';
import { Etapas } from './etapas';
import { Oportunidades } from './oportunidades';
import { Segmentos } from './segmentos';
import { Tareas } from './tareas';

// IT-817 (SPEC-CRM-002 §4, §5, §6 y §9; SPEC-CRM-001 §6.1; diseno-interfaz.md §7 y §9; NFR-USA-01). Patrón de IT-795,
// IT-816 e IT-818. Equivalencia (no verificación directa): jsdom no simula Enter sobre un botón nativo. (a) «abre con
// Enter» queda garantizado por ser un BUTTON nativo (o la tabla con role grid, que abre la fila con Enter); el envío se
// dispara con el evento submit, que es lo que hace el navegador al pulsar Enter. El orden de Tab se verifica como orden
// del DOM, no con Tab simulado. Literales copiados de `RutasDeCrm.cs`, no de los tipos de la aplicación (L4).
// «selector-responsable» se ejerce dentro del panel de la tarea (reasignar); «segmento-etiquetas» en la lista de segmentos.
// Datos ficticios. Lo que queda pendiente se responde; al final, verify() debe encontrar la cola vacía.

const PANEL = '.ui-panel-lateral';
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), textarea:not([disabled]), [role="combobox"], [tabindex]:not([tabindex="-1"])';
const ADMINISTRAR = 'crm.oportunidad.administrar';
const ETAPAS_ADMIN = 'crm.etapa.administrar';
const REGISTRAR_ACT = 'crm.actividad.registrar';
const CLASIFICACIONES = '/api/v1/ter/clasificaciones';

const ETAPA = {
  id: 'e-1',
  nombre: 'Contacto',
  orden: 1,
  probabilidadBase: 10,
  tipo: 'abierta',
  activa: true,
  version: 3,
};
const SEGMENTO = {
  id: 'seg-1',
  nombre: 'Flotilleros',
  criterios: { version: 1, roles: ['cliente'] },
  creadoEn: '2026-12-07T10:00:00-06:00',
  version: 1,
};
const OPORTUNIDAD = {
  id: 'o-9',
  tercero: { id: ANA.id, nombre: 'Ana Pérez' },
  titulo: 'Pedido de frenos',
  montoEstimado: 1500.5,
  moneda: 'MXN',
  etapa: { id: 'e-1', nombre: 'Contacto', tipo: 'abierta' },
  probabilidad: 10,
  fechaEsperada: null,
  responsable: { id: 'u-1', nombre: 'Luis Prueba' },
  estado: 'abierta',
  motivoCierreId: null,
  cerradaEn: null,
  relacionado: null,
  creadaPor: null,
  creadaEn: '2026-12-07T10:00:00-06:00',
  version: 1,
};

interface Montaje {
  f: ComponentFixture<unknown>;
  ctl: HttpTestingController;
  el: HTMLElement;
  /** Lo que responde a la relectura de la lista cuando el panel se cierra. */
  lista: object;
}

const enviarComoEnter = (form: HTMLFormElement) =>
  form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));

/** Responde las lecturas que el cierre del panel deja pendientes (la lista y los pendientes). */
function responderRelecturas(m: Montaje) {
  m.ctl
    .match((r) => r.method === 'GET')
    .forEach((r) => r.flush(r.request.url.endsWith('/pendientes') ? PENDIENTES : m.lista));
}

/** Cancela lo que sobre, solo para no dejar nada colgado después de verify(). */
function cancelarResto(m: Montaje) {
  m.ctl.match(() => true).forEach((r) => r.error(new ErrorEvent('cancelada-por-prueba')));
}

const sinEscritura = (ctl: HttpTestingController) =>
  ctl.expectNone((r) => r.method === 'POST' || r.method === 'PUT');

async function montarOportunidades(): Promise<Montaje> {
  const ctl = configurarCrm();
  await conSesion(ctl, permisosCrm(ADMINISTRAR));
  const f = TestBed.createComponent(Oportunidades);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${CRM}/oportunidades?pagina=1&tamano=50&estado=abierta`).flush(pag([]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, lista: pag([]) };
}

async function montarEtapas(): Promise<Montaje> {
  const ctl = configurarCrm();
  await conSesion(ctl, permisosCrm(ETAPAS_ADMIN));
  const f = TestBed.createComponent(Etapas);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${CRM}/etapas?pagina=1&tamano=50`).flush(pag([ETAPA]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, lista: pag([ETAPA]) };
}

async function montarSegmentos(): Promise<Montaje> {
  const ctl = configurarCrm();
  await conSesion(ctl, permisosCrm(ADMINISTRAR));
  const f = TestBed.createComponent(Segmentos);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${CRM}/segmentos?pagina=1&tamano=50`).flush(pag([SEGMENTO]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, lista: pag([SEGMENTO]) };
}

async function montarTareas(): Promise<Montaje> {
  const ctl = configurarCrm();
  await conSesion(ctl, permisosCrm(REGISTRAR_ACT));
  const f = TestBed.createComponent(Tareas);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${CRM}/tareas?pagina=1&tamano=50&alcance=mias&estado=abierta`).flush(pag([TAREA]));
  ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, lista: pag([TAREA]) };
}

interface Caso {
  nombre: string;
  montar(): Promise<Montaje>;
  /** Control que abre el panel y recibe el foco al cerrar: botón nativo o la tabla (role grid). */
  abridor(m: Montaje): HTMLElement;
  /** Abre el panel, respondiendo lo que pida al abrirse. */
  abrir(m: Montaje): Promise<void>;
  llenar(m: Montaje): Promise<void>;
  escritura: { metodo: string; url: string };
  verificar(cuerpo: Record<string, unknown>): void;
  respuesta: object;
  estado?: number;
  /** Sin aserción de foco: otra prueba ya lo cubre (el motivo va en el caso). */
  sinFoco?: boolean;
}

const superposicion = () => document.querySelector(PANEL) as HTMLElement;
const formulario = () => superposicion().querySelector('form') as HTMLFormElement;
const tabla = (m: Montaje) => m.el.querySelector('[role="grid"]') as HTMLElement;
const porSelector = (selector: string) => (m: Montaje) =>
  m.el.querySelector(selector) as HTMLElement;

async function abrirConClic(m: Montaje, c: Caso) {
  c.abridor(m).click();
  await asentar(m.f);
}

async function abrirConEnter(m: Montaje) {
  const t = tabla(m);
  t.focus();
  t.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
  await asentar(m.f);
}

async function responderClasificaciones(m: Montaje) {
  m.ctl.expectOne((r) => r.url === CLASIFICACIONES).flush(pag([]));
  await asentar(m.f);
}

async function elegirCliente(m: Montaje) {
  escribir(capa().querySelector('app-selector-tercero ui-busqueda input'), 'Ana');
  // El buscador espera un instante antes de pedir: se espera a la petición, sin tiempo fijo.
  let q: TestRequest | undefined;
  await vi.waitFor(
    async () => {
      await asentar(m.f);
      q ??= m.ctl.match((r) => r.url.endsWith('/ter/terceros') && r.params.get('q') === 'Ana')[0];
      expect(q, 'el buscador no pidió terceros').toBeDefined();
    },
    { timeout: 10000 },
  );
  q!.flush({ datos: [ANA], pagina: 1, tamano: 20, total: 1 });
  await asentar(m.f);
  await elegirOpcion(() => asentar(m.f), capa(), 'Cliente', 'Ana Pérez');
}

/** Abre la tarea con Enter en la tabla y entra al modo pedido. */
const tareaEn = (modo: string, alAbrir?: (m: Montaje) => Promise<void>) => async (m: Montaje) => {
  await abrirConEnter(m);
  const accion =
    modo === 'Cerrar'
      ? (superposicion().querySelector('[data-cerrar]') as HTMLElement | null)
      : boton(superposicion(), modo);
  accion?.click();
  await asentar(m.f);
  await alAbrir?.(m);
};

const CASOS: Caso[] = [
  {
    nombre: 'oportunidad nueva',
    montar: montarOportunidades,
    abridor: (m) => boton(m.el, 'Nueva oportunidad') as HTMLElement,
    abrir(m) {
      return abrirConClic(m, this);
    },
    async llenar(m) {
      await elegirCliente(m);
      escribir(campoPorEtiqueta(capa(), 'Título'), 'Pedido de frenos');
      escribir(campoPorEtiqueta(capa(), 'Monto estimado'), '1500.50');
      escribir(campoPorEtiqueta(capa(), 'Moneda'), 'MXN');
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: `${CRM}/oportunidades` },
    verificar: (c) =>
      expect(c).toEqual({
        terceroId: ANA.id,
        titulo: 'Pedido de frenos',
        montoEstimado: 1500.5,
        moneda: 'MXN',
      }),
    respuesta: OPORTUNIDAD,
    estado: 201,
  },
  {
    nombre: 'etapa nueva',
    montar: montarEtapas,
    abridor: porSelector('[data-nueva]'),
    abrir(m) {
      return abrirConClic(m, this);
    },
    async llenar(m) {
      escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Cotizada');
      escribir(campoPorEtiqueta(capa(), 'Orden'), '2');
      escribir(campoPorEtiqueta(capa(), 'Probabilidad base'), '40');
      await elegirOpcion(() => asentar(m.f), capa(), 'Tipo', 'Abierta');
    },
    escritura: { metodo: 'POST', url: `${CRM}/etapas` },
    verificar: (c) =>
      expect(c).toEqual({ nombre: 'Cotizada', orden: 2, probabilidadBase: 40, tipo: 'abierta' }),
    respuesta: { ...ETAPA, id: 'e-2', nombre: 'Cotizada' },
    estado: 201,
  },
  {
    nombre: 'etapa editada',
    // El foco tras la relectura de la tabla de etapas lo cubre IT-810 en etapas.spec.ts; aquí solo Esc sin escritura.
    sinFoco: true,
    montar: montarEtapas,
    abridor: tabla,
    abrir: abrirConEnter,
    async llenar(m) {
      escribir(campoPorEtiqueta(capa(), 'Probabilidad base'), '25');
      await asentar(m.f);
    },
    escritura: { metodo: 'PUT', url: `${CRM}/etapas/e-1` },
    // M3: la ficha de etapa debe mandar la versión que leyó.
    verificar: (c) => expect(c).toEqual({ version: ETAPA.version, probabilidadBase: 25 }),
    respuesta: { ...ETAPA, probabilidadBase: 25, version: 4 },
  },
  {
    nombre: 'segmento nuevo',
    montar: montarSegmentos,
    abridor: porSelector('[data-nuevo]'),
    async abrir(m) {
      await abrirConClic(m, this);
      await responderClasificaciones(m);
    },
    async llenar(m) {
      escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Mayoristas');
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: `${CRM}/segmentos` },
    verificar: (c) => expect(c).toEqual({ nombre: 'Mayoristas', criterios: { version: 1 } }),
    respuesta: { ...SEGMENTO, id: 'seg-2', nombre: 'Mayoristas' },
  },
  {
    nombre: 'segmento editado',
    montar: montarSegmentos,
    abridor: tabla,
    async abrir(m) {
      await abrirConEnter(m);
      await responderClasificaciones(m);
    },
    async llenar(m) {
      escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Flotilleros norte');
      await asentar(m.f);
    },
    escritura: { metodo: 'PUT', url: `${CRM}/segmentos/seg-1` },
    verificar: (c) => expect(c).toEqual({ nombre: 'Flotilleros norte', version: SEGMENTO.version }),
    respuesta: { ...SEGMENTO, nombre: 'Flotilleros norte', version: 2 },
  },
  {
    nombre: 'tarea: cerrar',
    montar: montarTareas,
    abridor: tabla,
    abrir: tareaEn('Cerrar'),
    async llenar(m) {
      escribir(superposicion().querySelector('textarea'), 'Compró dos piezas');
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: `${CRM}/tareas/ta-1/cerrar` },
    verificar: (c) => expect(c).toEqual({ resultado: 'Compró dos piezas', version: TAREA.version }),
    respuesta: { ...TAREA, estado: 'cerrada', resultado: 'Compró dos piezas', version: 4 },
  },
  {
    nombre: 'tarea: corregir',
    montar: montarTareas,
    abridor: tabla,
    abrir: tareaEn('Corregir'),
    async llenar(m) {
      escribir(campoPorEtiqueta(capa(), 'Asunto'), 'Otro asunto');
      await asentar(m.f);
    },
    escritura: { metodo: 'PUT', url: `${CRM}/tareas/ta-1` },
    verificar: (c) => expect(c).toEqual({ asunto: 'Otro asunto', version: TAREA.version }),
    respuesta: { ...TAREA, asunto: 'Otro asunto', version: 4 },
  },
  {
    nombre: 'tarea: reasignar (selector de responsable)',
    montar: montarTareas,
    abridor: tabla,
    abrir: tareaEn('Reasignar', async (m) => {
      m.ctl
        .expectOne((r) => r.url === `${CRM}/responsables`)
        .flush(pag([{ id: 'u-2', nombre: 'Marta Prueba' }]));
      await asentar(m.f);
    }),
    async llenar(m) {
      await elegirOpcion(() => asentar(m.f), capa(), 'Nuevo responsable', 'Marta Prueba');
    },
    escritura: { metodo: 'POST', url: `${CRM}/tareas/ta-1/reasignar` },
    verificar: (c) => expect(c).toEqual({ responsableId: 'u-2', version: TAREA.version }),
    respuesta: { ...TAREA, responsable: { id: 'u-2', nombre: 'Marta Prueba' }, version: 4 },
  },
];

describe('IT-817: teclado completo en los paneles de CRM (diseno-interfaz.md §9; NFR-USA-01)', () => {
  // En Windows el CDK devuelve el foco más tarde: la prueba tiene más margen que la espera por el foco.
  vi.setConfig({ testTimeout: 20000 });
  let restaurar: () => void;
  let vigente: Montaje | null = null;
  const montar = async (c: Caso) => (vigente = await c.montar());
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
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
      restaurar();
    }
  });

  for (const c of CASOS) {
    it(`${c.nombre}: control que abre nativo (BUTTON o tabla con role grid), sin tabindex positivo, envío último en orden de Tab (orden del DOM) y sin hallazgos de axe`, async () => {
      const m = await montar(c);
      const abridor = c.abridor(m);
      expect(abridor).not.toBeNull();
      // (a) el control que abre es nativo o la tabla de filas activables: un div con (click) no entra en el orden de Tab.
      if (abridor.getAttribute('role') === 'grid') {
        expect(Number(abridor.getAttribute('tabindex') ?? 0)).toBeLessThanOrEqual(0);
      } else {
        expect(abridor.tagName, 'el botón que abre debe ser un BUTTON').toBe('BUTTON');
      }
      abridor.focus();
      await c.abrir(m);
      const p = superposicion();
      expect(p, 'el panel no se abrió').not.toBeNull();
      const controles = Array.from(p.querySelectorAll<HTMLElement>(FOCALIZABLES));
      expect(controles.length).toBeGreaterThan(1);
      expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
      expect(p.querySelector('[onclick]')).toBeNull();
      const envio = p.querySelector('form button[type="submit"]') as HTMLButtonElement | null;
      expect(envio).not.toBeNull();
      const ordenTab = controles.filter((x) => x.tagName !== 'DIV');
      expect(ordenTab[ordenTab.length - 1]).toBe(envio);
      expect(await violacionesAxe(p)).toEqual([]);
      responderRelecturas(m);
    });

    it(`${c.nombre}: Esc cierra sin petición de escritura y devuelve el foco a quien lo abrió`, async () => {
      const m = await montar(c);
      const abridor = c.abridor(m);
      abridor.focus();
      await c.abrir(m);
      superposicion().dispatchEvent(
        new KeyboardEvent('keydown', {
          key: 'Escape',
          keyCode: 27,
          bubbles: true,
          cancelable: true,
        }),
      );
      await asentar(m.f);
      expect(superposicion()).toBeNull();
      expect(abridor.isConnected, 'el control que abrió ya no está en la página').toBe(true);
      sinEscritura(m.ctl);
      if (c.sinFoco) {
        responderRelecturas(m);
        return;
      }
      // Como en IT-810: con la relectura de la lista todavía en vuelo se espera el foco; responderla antes re-dibuja la
      // tabla y, en Windows (donde el CDK devuelve el foco más tarde), el foco se pierde en body.
      await vi.waitFor(() => expect(document.activeElement, 'el foco no volvió').toBe(abridor), {
        timeout: 10000,
      });
      responderRelecturas(m);
      await asentar(m.f);
      expect(document.activeElement, 'tras la relectura, el foco se perdió').toBe(abridor);
    });

    it(`${c.nombre}: Enter dos veces (evento submit) produce una sola escritura con Idempotency-Key y lo capturado`, async () => {
      const m = await montar(c);
      await c.abrir(m);
      await c.llenar(m);
      // M4: la segunda pulsación no debe producir otra petición.
      enviarComoEnter(formulario());
      enviarComoEnter(formulario());
      await asentar(m.f);
      const q = m.ctl.expectOne(
        (r) => r.method === c.escritura.metodo && r.url === c.escritura.url,
      );
      c.verificar(q.request.body as Record<string, unknown>);
      expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
      q.flush(c.respuesta, { status: c.estado ?? 200, statusText: 'OK' });
      await asentar(m.f);
      responderRelecturas(m);
      await asentar(m.f);
      responderRelecturas(m);
    });
  }

  it('segmentos: la lista con las etiquetas de criterios (segmento-etiquetas) no tiene hallazgos de axe', async () => {
    const m = await montarSegmentos();
    expect(m.el.textContent).toContain('Flotilleros');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
