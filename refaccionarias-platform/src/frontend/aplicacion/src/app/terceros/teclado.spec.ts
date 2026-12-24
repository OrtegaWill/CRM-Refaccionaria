import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { Router } from '@angular/router';
import type { HttpTestingController } from '@angular/common/http/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { ANA, configurarConRuta, pagina, permisos } from '../../pruebas/ter-cat';
import { ClasificacionesTer } from './clasificaciones-ter';
import { TerceroFicha } from './tercero-ficha';
import { Terceros } from './terceros';
import { Unidades } from './unidades';

// IT-795 (SPEC-TER-001 §5.1 y §6; diseno-interfaz.md §7 y §9; NFR-USA-01).
// Equivalencia (no verificación directa): jsdom no simula Enter sobre un botón nativo. (a) «abre con Enter» queda
// garantizado por ser un BUTTON nativo (prueba de tagName); el envío se dispara con el evento submit, que es lo que
// hace el navegador al pulsar Enter. El orden de Tab se verifica como orden del DOM, no con Tab simulado.
// Datos ficticios. Cada prueba responde o cancela lo que deja pendiente (lección de `enElAire`, ventas/cobro.ts).

const LISTA = `${API}/ter/terceros`;
const T = `${LISTA}/t-1`;
const CLAS = `${API}/ter/clasificaciones?pagina=1&tamano=200`;
const L = `${API}/ter/unidades`;
const TIPOS = `${API}/ter/tipos-unidad?pagina=1&tamano=200`;
const CL = `${API}/ter/clasificaciones`;
const vacia = { datos: [], pagina: 1, tamano: 200, total: 0 };
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement;
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), [role="combobox"], [tabindex]:not([tabindex="-1"])';

interface Montaje {
  f: ComponentFixture<unknown>;
  ctl: HttpTestingController;
  el: HTMLElement;
}

/** Enter sobre un campo de un formulario envía el formulario: el mismo evento que dispara el navegador. */
const enviarComoEnter = (form: HTMLFormElement) =>
  form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));

/** Elige la primera opción de un selector (combobox) dentro del panel. */
async function elegirPrimera(m: Montaje, indice: number) {
  const combo = panel().querySelectorAll<HTMLElement>('ui-selector [role="combobox"]')[indice];
  combo.click();
  await asentar(m.f);
  (document.querySelector('[role="option"]') as HTMLElement).click();
  await asentar(m.f);
}

/** Cancela lo que quedó pendiente al terminar la prueba: ninguna petición se queda sin responder. */
function cancelarResto(m: Montaje) {
  m.ctl.match(() => true).forEach((r) => r.error(new ErrorEvent('cancelada-por-prueba')));
}

const sinEscritura = (ctl: HttpTestingController) =>
  ctl.expectNone((r) => r.method === 'POST' || r.method === 'PUT');

interface Caso {
  nombre: string;
  montar(): Promise<Montaje>;
  /** Botón que abre el formulario: recibe el foco al cerrar. */
  abridor(m: Montaje): HTMLElement;
  /** Abre el formulario, respondiendo lo que pida al abrirse. */
  abrir(m: Montaje): Promise<void>;
  /** Captura lo mínimo para que el envío salga. */
  llenar(m: Montaje): Promise<void>;
  /** Respuestas intermedias antes de la escritura final (duplicados, confirmación). */
  intermedias?(m: Montaje): Promise<void>;
  /** Escritura final esperada: exactamente una. */
  escritura: { metodo: string; url: string };
  /** Comprobaciones del cuerpo de la escritura final. */
  verificar?(cuerpo: Record<string, unknown>): void;
  /** Fallo de producto conocido: el foco no vuelve a quien abrió. Se omite con motivo y se reporta. */
  focoRoto?: string;
}

const CASOS: Caso[] = [
  {
    nombre: 'tercero nuevo',
    async montar() {
      const ctl = configurar();
      await conSesion(ctl, permisos('ter.tercero.consultar', 'ter.tercero.crear'));
      // Al crear, la pantalla navega a la ficha: la ruta no existe en esta prueba.
      vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
      const f = TestBed.createComponent(Terceros);
      f.detectChanges();
      ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([]));
      await asentar(f);
      return { f, ctl, el: f.nativeElement as HTMLElement };
    },
    abridor: (m) => boton(m.el, 'Nuevo tercero') as HTMLElement,
    async abrir(m) {
      this.abridor(m).click();
      await asentar(m.f);
      m.ctl.expectOne(CLAS).flush(vacia);
      await asentar(m.f);
    },
    async llenar(m) {
      escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Cliente de prueba');
      await asentar(m.f);
    },
    async intermedias(m) {
      // §6.1: antes de crear se buscan coincidencias; con dos envíos seguidos solo sale una búsqueda.
      const form = panel().querySelector('form') as HTMLFormElement;
      enviarComoEnter(form);
      enviarComoEnter(form);
      await asentar(m.f);
      m.ctl
        .expectOne((r) => r.method === 'POST' && r.url === `${LISTA}/buscar-duplicados`)
        .flush({ coincidencias: [] });
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: LISTA },
    verificar: (c) => expect(c['nombre']).toBe('Cliente de prueba'),
  },
  {
    nombre: 'edición de tercero',
    async montar() {
      const ctl = configurarConRuta('t-1');
      await conSesion(ctl, permisos('ter.tercero.consultar', 'ter.tercero.editar'));
      const f = TestBed.createComponent(TerceroFicha);
      f.detectChanges();
      await asentar(f);
      ctl.expectOne(T).flush(ANA);
      ctl.expectOne(CLAS).flush(vacia);
      await asentar(f);
      return { f, ctl, el: f.nativeElement as HTMLElement };
    },
    abridor: (m) => m.el.querySelector('[data-editar]') as HTMLElement,
    async abrir(m) {
      this.abridor(m).click();
      await asentar(m.f);
    },
    async llenar(m) {
      escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Cliente de prueba editado');
      await asentar(m.f);
    },
    async intermedias(m) {
      const form = panel().querySelector('form') as HTMLFormElement;
      enviarComoEnter(form);
      enviarComoEnter(form);
      await asentar(m.f);
    },
    escritura: { metodo: 'PUT', url: T },
    // M3: la edición debe mandar la versión que leyó.
    verificar: (c) => expect(c['version']).toBe(ANA.version),
  },
  {
    nombre: 'contacto',
    async montar() {
      const ctl = configurarConRuta('t-1');
      await conSesion(ctl, permisos('ter.tercero.consultar', 'ter.tercero.editar'));
      const f = TestBed.createComponent(TerceroFicha);
      f.detectChanges();
      await asentar(f);
      ctl.expectOne(T).flush(ANA);
      ctl.expectOne(CLAS).flush(vacia);
      await asentar(f);
      boton(f.nativeElement, 'Contactos')?.click();
      await asentar(f);
      ctl.expectOne(`${T}/contactos?pagina=1&tamano=200&activo=true`).flush(vacia);
      await asentar(f);
      return { f, ctl, el: f.nativeElement as HTMLElement };
    },
    abridor: (m) => m.el.querySelector('[data-nuevo]') as HTMLElement,
    async abrir(m) {
      this.abridor(m).click();
      await asentar(m.f);
    },
    async llenar(m) {
      escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Contacto de prueba');
      escribir(campoPorEtiqueta(panel(), 'Correo'), 'contacto@ejemplo.test');
      await asentar(m.f);
    },
    async intermedias(m) {
      const form = panel().querySelector('form') as HTMLFormElement;
      enviarComoEnter(form);
      enviarComoEnter(form);
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: `${T}/contactos` },
  },
  {
    nombre: 'dirección',
    async montar() {
      const ctl = configurarConRuta('t-1');
      await conSesion(ctl, permisos('ter.tercero.consultar', 'ter.tercero.editar'));
      const f = TestBed.createComponent(TerceroFicha);
      f.detectChanges();
      await asentar(f);
      ctl.expectOne(T).flush(ANA);
      ctl.expectOne(CLAS).flush(vacia);
      await asentar(f);
      boton(f.nativeElement, 'Direcciones')?.click();
      await asentar(f);
      ctl.expectOne(`${T}/direcciones?pagina=1&tamano=200&activo=true`).flush(vacia);
      await asentar(f);
      return { f, ctl, el: f.nativeElement as HTMLElement };
    },
    abridor: (m) => m.el.querySelector('[data-nueva]') as HTMLElement,
    async abrir(m) {
      this.abridor(m).click();
      await asentar(m.f);
    },
    async llenar(m) {
      // El tipo es un selector: se elige con teclado o ratón, lo mismo para la persona.
      await elegirPrimera(m, 0);
    },
    async intermedias(m) {
      const form = panel().querySelector('form') as HTMLFormElement;
      enviarComoEnter(form);
      enviarComoEnter(form);
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: `${T}/direcciones` },
  },
  {
    nombre: 'unidad (tipo y propietario)',
    async montar() {
      const ctl = configurar();
      await conSesion(ctl, permisos('ter.unidad.administrar', 'ter.tercero.consultar'));
      const f = TestBed.createComponent(Unidades);
      f.detectChanges();
      ctl.expectOne(`${L}?pagina=1&tamano=50&estado=activa`).flush(pagina([]));
      await asentar(f);
      return { f, ctl, el: f.nativeElement as HTMLElement };
    },
    abridor: (m) => boton(m.el, 'Nueva unidad') as HTMLElement,
    async abrir(m) {
      this.abridor(m).click();
      await asentar(m.f);
      m.ctl.expectOne(TIPOS).flush(pagina([{ id: 'tu-1', nombre: 'Tipo de prueba' }]));
      await asentar(m.f);
    },
    async llenar(m) {
      await elegirPrimera(m, 0); // tipo de unidad
      escribir(campoPorEtiqueta(panel(), 'Identificador'), 'ZZ-100');
      escribir(campoPorEtiqueta(panel(), 'Descripción'), 'Unidad de prueba');
      const buscar = panel().querySelector('ui-busqueda input') as HTMLInputElement;
      escribir(buscar, 'Ana');
      buscar.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
      await asentar(m.f);
      m.ctl
        .expectOne(`${API}/ter/terceros?pagina=1&tamano=20&q=Ana&rol=cliente`)
        .flush(pagina([{ id: 't-1', nombre: 'Ana Pérez' }]));
      await asentar(m.f);
      await elegirPrimera(m, 1); // propietario
    },
    async intermedias(m) {
      const form = panel().querySelector('form') as HTMLFormElement;
      enviarComoEnter(form);
      enviarComoEnter(form);
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: L },
    verificar: (c) => expect(c['identificador']).toBe('ZZ-100'),
  },
  {
    nombre: 'clasificación de terceros',
    async montar() {
      const ctl = configurar();
      await conSesion(ctl, permisos('ter.tercero.consultar', 'ter.tercero.editar'));
      const f = TestBed.createComponent(ClasificacionesTer);
      f.detectChanges();
      ctl.expectOne(`${CL}?pagina=1&tamano=50`).flush(pagina([]));
      await asentar(f);
      return { f, ctl, el: f.nativeElement as HTMLElement };
    },
    abridor: (m) => m.el.querySelector('[data-nueva]') as HTMLElement,
    async abrir(m) {
      this.abridor(m).click();
      await asentar(m.f);
    },
    async llenar(m) {
      escribir(campoPorEtiqueta(panel(), 'Clave'), 'CLI-PRUEBA');
      escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Clase de prueba');
      await asentar(m.f);
    },
    async intermedias(m) {
      const form = panel().querySelector('form') as HTMLFormElement;
      enviarComoEnter(form);
      enviarComoEnter(form);
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: CL },
  },
  {
    nombre: 'cambio de propietario',
    async montar() {
      const ctl = configurar();
      await conSesion(ctl, permisos('ter.unidad.administrar', 'ter.tercero.consultar'));
      const f = TestBed.createComponent(Unidades);
      f.detectChanges();
      ctl.expectOne(`${L}?pagina=1&tamano=50&estado=activa`).flush(
        pagina([
          {
            id: 'u-1',
            tipoUnidadId: 'tu-1',
            tipoUnidad: { id: 'tu-1', nombre: 'Tipo de prueba' },
            identificador: 'AB-123',
            descripcion: 'Unidad de prueba',
            medidaUso: 'kilometros',
            lecturaUso: 1500,
            estado: 'activa',
            propietarioActual: {
              terceroId: 't-1',
              nombre: 'Ana Pérez',
              desde: '2026-11-01T10:00:00-06:00',
            },
            version: 7,
          },
        ]),
      );
      await asentar(f);
      return { f, ctl, el: f.nativeElement as HTMLElement };
    },
    // Diseño 2026-12: «Cambiar propietario» está en «Más acciones»; el foco vuelve a ese botón de la fila.
    abridor: (m) => m.el.querySelector('[data-mas-acciones]') as HTMLElement,
    async abrir(m) {
      this.abridor(m).click();
      await asentar(m.f);
      (document.querySelector('.ui-dialogo [data-cambiar-propietario]') as HTMLElement).click();
      await asentar(m.f);
    },
    async llenar(m) {
      const buscar = panel().querySelector('ui-busqueda input') as HTMLInputElement;
      escribir(buscar, 'Beto');
      buscar.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
      await asentar(m.f);
      m.ctl
        .expectOne(`${API}/ter/terceros?pagina=1&tamano=20&q=Beto&rol=cliente`)
        .flush(pagina([{ id: 't-2', nombre: 'Beto Ruiz' }]));
      await asentar(m.f);
      await elegirPrimera(m, 0);
    },
    async intermedias(m) {
      // Enter dos veces: el formulario abre una sola confirmación y la respuesta es una sola petición.
      const form = panel().querySelector('form') as HTMLFormElement;
      enviarComoEnter(form);
      enviarComoEnter(form);
      await asentar(m.f);
      expect(document.querySelectorAll('.ui-dialogo').length).toBe(1);
      boton(dialogo(), 'Confirmar cambio')?.click();
      await asentar(m.f);
    },
    escritura: { metodo: 'POST', url: `${L}/u-1/cambiar-propietario` },
  },
];

describe('IT-795: teclado completo en los formularios de Terceros (diseno-interfaz.md §9; NFR-USA-01)', () => {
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
    it(`${c.nombre}: botón que abre nativo (BUTTON), sin tabindex positivo, envío como último control en orden de Tab (orden del DOM) y sin hallazgos de axe`, async () => {
      const m = await montar(c);
      const abridor = c.abridor(m);
      expect(abridor).not.toBeNull();
      // (b) el botón que abre es un control nativo: un div con (click) no entra en el orden de Tab.
      expect(abridor.tagName, 'el botón que abre el formulario debe ser un BUTTON').toBe('BUTTON');
      abridor.focus();
      await c.abrir(m);
      const p = panel();
      expect(p).not.toBeNull();
      const controles = Array.from(p.querySelectorAll<HTMLElement>(FOCALIZABLES));
      expect(controles.length).toBeGreaterThan(2);
      // Sin tabindex positivo ni controles solo de ratón.
      expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
      expect(p.querySelector('[onclick]')).toBeNull();
      // El envío es el último control en orden de Tab (el contenedor del panel, un div con tabindex, no cuenta).
      const envio = p.querySelector('form button[type="submit"]') as HTMLButtonElement;
      expect(envio).not.toBeNull();
      const ordenTab = controles.filter((x) => x.tagName !== 'DIV');
      expect(ordenTab[ordenTab.length - 1]).toBe(envio);
      expect(await violacionesAxe(p)).toEqual([]);
      cancelarResto(m);
    });

    // Con fallo de producto conocido la prueba queda omitida (it.skip) con su motivo; no se quita la comprobación.
    const itEsc = c.focoRoto ? it.skip : it;
    itEsc(
      `${c.nombre}: Esc cierra sin petición y devuelve el foco a quien lo abrió${c.focoRoto ? ` [omitida: ${c.focoRoto}]` : ''}`,
      async () => {
        const m = await montar(c);
        const abridor = c.abridor(m);
        abridor.focus();
        await c.abrir(m);
        expect(abridor.isConnected, 'tras abrir, el botón que abrió ya no está en la página').toBe(
          true,
        );
        panel().dispatchEvent(
          new KeyboardEvent('keydown', {
            key: 'Escape',
            keyCode: 27,
            bubbles: true,
            cancelable: true,
          }),
        );
        await asentar(m.f);
        expect(panel()).toBeNull();
        expect(
          abridor.isConnected,
          'el botón que abrió el formulario ya no está en la página',
        ).toBe(true);
        expect(document.activeElement).toBe(abridor);
        sinEscritura(m.ctl);
        cancelarResto(m);
      },
    );

    it(`${c.nombre}: el envío del formulario (evento submit, equivalente a Enter) produce una sola escritura con lo capturado`, async () => {
      const m = await montar(c);
      await c.abrir(m);
      await c.llenar(m);
      if (c.intermedias) await c.intermedias(m);
      else {
        const form = panel().querySelector('form') as HTMLFormElement;
        enviarComoEnter(form);
        enviarComoEnter(form);
        await asentar(m.f);
      }
      const escritura = m.ctl.expectOne(
        (r) => r.method === c.escritura.metodo && r.url === c.escritura.url,
      );
      c.verificar?.(escritura.request.body as Record<string, unknown>);
      expect(escritura.request.headers.get('Idempotency-Key')).toBeTruthy();
      escritura.flush({ ...ANA, id: 'x-1' });
      await asentar(m.f);
      expect(panel()).toBeNull();
      cancelarResto(m);
    });
  }
});
