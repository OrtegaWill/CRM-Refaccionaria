import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
import { vi } from 'vitest';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  campoPorEtiqueta,
  capa,
  configurar,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  FORMA_EFECTIVO,
  FORMA_TARJETA,
  FORMAS_URL,
  MOTIVOS_URL,
  PERMISOS_DE_CAJA,
  POS,
  TURNO_ABIERTO,
  VEN,
  configurarVen,
} from '../../pruebas/ven';
import { CancelacionPanel } from './cancelacion-panel';
import { DevolucionPanel } from './devolucion-panel';
import { SaldoFavorDialogo } from './saldo-favor-dialogo';
import { TurnoActual } from './turno-actual';

/**
 * Teclado completo en los formularios y diálogos de dinero de Ventas y Caja (IT-919; diseno-interfaz.md §7 y §9,
 * NFR-USA-01). Patrón de `taller/teclado.spec.ts` y `credito/teclado.spec.ts`. Equivalencia, no verificación directa:
 * jsdom no simula Enter sobre un botón ni el recorrido con Tab; (a) «se abre con Enter» queda garantizado por ser un
 * BUTTON nativo, (b) el orden de Tab se verifica como orden del DOM y (c) Enter es el evento `submit` del formulario (o el
 * clic del botón nativo en los paneles sin formulario). Sin esperas fijas: el foco y las respuestas se esperan por estado.
 * Datos ficticios; sin cambios de producto. Cobro y aplicación de anticipo quedan fuera: no son formularios con envío
 * propio (el cobro entrega a quien lo abrió y el anticipo aplica con un botón en medio del diálogo).
 */
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), textarea:not([disabled]), select:not([disabled]), [role="combobox"], [tabindex]:not([tabindex="-1"])';
const TOPE = 30000;
const REEMBOLSOS = `${POS}/reembolsos`;
const CAJA_CON_RETIROS = [...PERMISOS_DE_CAJA, 'pos.movimiento.autorizar_retiro'];

interface Montaje {
  f: ComponentFixture<unknown>;
  ctl: HttpTestingController;
  el: HTMLElement;
}

interface Caso {
  nombre: string;
  montar(): Promise<Montaje>;
  /** Botón nativo que abre el formulario (y recibe el foco al cerrar con Esc). Sin él, el formulario ya está a la vista. */
  abridor?: (m: Montaje) => HTMLElement;
  /** Responde lo que el formulario pide al abrirse. */
  alAbrir?(m: Montaje): Promise<void>;
  /** El contenedor del formulario: el diálogo o panel lateral, o el elemento de la pantalla. */
  contenedor(m: Montaje): HTMLElement | null;
  /** Captura lo mínimo para que el envío salga. */
  llenar(m: Montaje): Promise<void>;
  /** Selector del botón de envío dentro del contenedor. */
  envio: string;
  escritura: { metodo: string; url: string };
  verificar(cuerpo: Record<string, unknown>): void;
  /**
   * DEFECTO DE PRODUCTO (reportado en IT-919, no corregido aquí): el segundo Enter alcanza a salir antes de que el diálogo
   * marque «guardando», y salen dos peticiones. Mientras no se corrija, la prueba exige que sean la MISMA escritura lógica
   * (misma Idempotency-Key y mismo cuerpo), con lo que el servidor registra una sola.
   */
  doblePeticionConocida?: boolean;
}

const enSuperposicion = () =>
  capa().querySelector('.ui-dialogo, .ui-panel-lateral') as HTMLElement | null;
const esc = (raiz: HTMLElement) =>
  raiz.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
  );
const clave = (q: { request: { headers: { get(n: string): string | null } } }) =>
  q.request.headers.get('Idempotency-Key');

// ---- Turno (apertura, movimiento, arqueo y corte) ----
const MOTIVO_CAJA = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  activo: true,
  tipo: 'movimientoCaja',
};
async function montarTurno(abierto: boolean): Promise<Montaje> {
  const ctl = configurar([], { banderas: { venPos: true } });
  await conSesion(ctl, permisos(...CAJA_CON_RETIROS));
  const f = TestBed.createComponent(TurnoActual);
  f.detectChanges();
  if (abierto) {
    ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(f);
    ctl.expectOne((r) => r.url === `${POS}/turnos/t-1/movimientos`).flush(pagina([]));
  } else {
    ctl
      .expectOne(`${POS}/turnos/actual`)
      .flush({ codigo: 'pos.turno.no_abierto' }, { status: 404, statusText: 'x' });
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/cajas`)
      .flush(
        pagina([
          {
            id: 'cj-1',
            clave: 'C1',
            nombre: 'Caja de prueba',
            activa: true,
            turnoAbierto: false,
            dispositivoId: null,
            version: 1,
          },
        ]),
      );
  }
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
const alAbrirConFormas = async (m: Montaje) => {
  await asentar(m.f);
  m.ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([FORMA_EFECTIVO, FORMA_TARJETA], 200));
  await asentar(m.f);
};

// ---- Cancelación y devolución (paneles del detalle del documento) ----
const MOTIVO_VENTA = { id: 'mo-1', clave: 'M1', descripcion: 'Motivo de prueba', activo: true };
const EFECTIVO = {
  pagoId: 'pg-1',
  formaPagoId: 'f-1',
  descripcion: 'Efectivo',
  importe: 306.24,
  cambio: 0,
  reembolsado: 100,
  reembolsable: 206.24,
};
const DOC = {
  id: 'doc-1',
  folio: 'A-000123',
  estado: 'confirmado',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  moneda: 'MXN',
  total: 306.24,
  saldoPorPagar: 0,
  version: 3,
  lineas: [
    {
      id: 'l-1',
      codigo: 'COD-001',
      descripcion: 'Concepto de prueba uno',
      cantidad: 3,
      cantidadDevuelta: 2,
      importe: 306.24,
      almacenId: 'al-1',
    },
  ],
};
const CALCULO = {
  documentoId: 'doc-1',
  folio: 'A-000123',
  fechaDocumento: '2026-12-02',
  diasTranscurridos: 1,
  plazoDias: 14,
  fueraDePlazo: false,
  lineas: [
    {
      lineaId: 'l-1',
      vendida: 3,
      devueltaAntes: 2,
      devolvible: 1,
      cantidad: 1,
      importe: 117.5,
      base: 101.29,
      impuestos: [],
      destino: 'vendible',
    },
  ],
  importeDevolucion: 117.5,
  desglose: {
    absorbidoPorSaldoPendiente: 0,
    absorbidoPorCredito: 0,
    aResolver: 117.5,
    aPagosDeCaja: 117.5,
    aSaldoFavorAplicado: 0,
    aAnticipos: 0,
  },
  requiereAutorizacion: [],
  version: 3,
};
const BANDERAS_DOC = { banderas: { venPos: true, devoluciones: true, anticipos: true } };
const PAGOS = `${POS}/reembolsos/pagos-reembolsables`;
const TURNO = { abierto: true, deDiaAnterior: false };
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));

async function montarPanelDeDocumento(cual: 'cancelacion' | 'devolucion'): Promise<Montaje> {
  const ctl = configurar([], BANDERAS_DOC);
  await conSesion(
    ctl,
    permisos(
      'ven.venta.crear',
      'ven.venta.cancelar',
      'ven.devolucion.registrar',
      'pos.cobro.registrar',
    ),
  );
  const f =
    cual === 'cancelacion'
      ? TestBed.createComponent(CancelacionPanel)
      : TestBed.createComponent(DevolucionPanel);
  f.componentRef.setInput('doc', cual === 'cancelacion' ? { ...DOC, lineas: [] } : DOC);
  f.detectChanges();
  const tipo = cual === 'cancelacion' ? 'cancelacionVenta' : 'devolucionVenta';
  ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([{ ...MOTIVO_VENTA, tipo }]));
  await asentar(f);
  const c = f.componentInstance as unknown as {
    motivoId: { set(v: string): void };
    destinos?: { set(v: object): void };
    resolucion?: { set(v: string): void };
  };
  const el = f.nativeElement as HTMLElement;
  if (cual === 'cancelacion') {
    ctl.expectOne((r) => r.url === PAGOS).flush({ pagos: [EFECTIVO], turnoActual: TURNO });
    ctl
      .expectOne((r) => r.url === FORMAS_URL)
      .flush(pagina([{ id: 'f-1', clave: 'EFE', requiereReferencia: false }]));
  } else {
    c.resolucion!.set('reembolso');
    c.destinos!.set({ 'l-1': 'vendible' });
    escribir(el.querySelector('[data-devolver]'), '1');
    await asentar(f);
    // Antirrebote del cálculo: se espera la petición en vez de dormir un tiempo fijo.
    const calculo = await vi.waitFor(() => ctl.expectOne(`${VEN}/devoluciones/calcular`), {
      timeout: 5000,
    });
    calculo.flush(CALCULO);
    await asentar(f);
    ctl
      .expectOne((r) => r.url === PAGOS)
      .flush({ pagos: [{ ...EFECTIVO, reembolsable: 306.24 }], turnoActual: TURNO });
    ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([{ id: 'f-1', clave: 'f-1' }]));
  }
  await asentar(f);
  c.motivoId.set('mo-1');
  await asentar(f);
  return { f, ctl, el };
}

// ---- Saldo a favor (diálogo que abre «Pendientes de cobro») ----
const SALDO = { datos: [], pagina: 1, tamano: 1, total: 1, saldoTotal: 120 };
const DOC_SALDO = {
  id: 'doc-1',
  folio: 'A-000777',
  estado: 'confirmado',
  moneda: 'MXN',
  saldoPorPagar: 500,
  version: 4,
  lineas: [],
};
/** Quien abre el diálogo es un botón nativo enfocado, como el de la fila de «Pendientes de cobro». */
const abridorSaldo = (): HTMLButtonElement => {
  const b = document.createElement('button');
  b.type = 'button';
  b.textContent = 'Aplicar saldo a favor del documento';
  b.addEventListener('click', () => {
    TestBed.inject(SuperposicionServicio).abrirDialogo(SaldoFavorDialogo, {
      titulo: 'Saldo a favor para A-000777',
      datos: { documentoId: 'doc-1', folio: 'A-000777', clienteId: 't-1' },
    });
  });
  document.body.appendChild(b);
  return b;
};
let abridores: HTMLElement[] = [];
@Component({ selector: 'app-anfitrion-de-prueba', template: '' })
class Anfitrion {}

const CASOS: Caso[] = [
  {
    nombre: 'apertura de turno',
    montar: () => montarTurno(false),
    contenedor: (m) => m.el.querySelector('[data-abrir-turno]'),
    async llenar(m) {
      await elegirOpcion(() => asentar(m.f), m.el, 'Caja', 'C1');
      escribir(campoPorEtiqueta(m.el, 'Fondo inicial'), '500');
      await asentar(m.f);
    },
    envio: '[data-abrir]',
    escritura: { metodo: 'POST', url: `${POS}/turnos` },
    verificar: (c) => expect(c).toEqual({ cajaId: 'cj-1', fondoInicial: 500 }),
  },
  {
    nombre: 'movimiento de caja',
    montar: () => montarTurno(true),
    abridor: (m) => m.el.querySelector('[data-movimiento]') as HTMLElement,
    async alAbrir(m) {
      await asentar(m.f);
      for (const q of m.ctl.match((r) => r.url === MOTIVOS_URL))
        q.flush(pagina([MOTIVO_CAJA], 200));
      await asentar(m.f);
    },
    contenedor: enSuperposicion,
    async llenar(m) {
      escribir(campoPorEtiqueta(capa(), 'Importe'), '200');
      await elegirOpcion(() => asentar(m.f), capa(), 'Motivo', 'Motivo de prueba');
    },
    envio: '[data-guardar-movimiento]',
    escritura: { metodo: 'POST', url: `${POS}/turnos/t-1/movimientos` },
    verificar: (c) =>
      expect(c).toEqual({
        movimientoId: expect.any(String),
        tipo: 'retiro',
        importe: 200,
        motivoId: 'mo-1',
      }),
  },
  {
    nombre: 'arqueo',
    montar: () => montarTurno(true),
    abridor: (m) => m.el.querySelector('[data-arqueo]') as HTMLElement,
    alAbrir: alAbrirConFormas,
    contenedor: enSuperposicion,
    async llenar(m) {
      escribir(campoPorEtiqueta(capa(), 'Contado en Efectivo'), '10');
      await asentar(m.f);
    },
    envio: '[data-guardar-arqueo]',
    escritura: { metodo: 'POST', url: `${POS}/turnos/t-1/arqueo` },
    verificar: (c) => {
      expect(c['arqueoId']).toEqual(expect.any(String));
      expect(Array.isArray(c['declarado'])).toBe(true);
    },
  },
  {
    nombre: 'cierre de turno (corte)',
    montar: () => montarTurno(true),
    abridor: (m) => m.el.querySelector('[data-corte]') as HTMLElement,
    alAbrir: alAbrirConFormas,
    contenedor: enSuperposicion,
    async llenar(m) {
      // Con todas las formas contadas no hay aviso de «formas sin contar» entre el Enter y el envío.
      escribir(campoPorEtiqueta(capa(), 'Contado en Efectivo'), '10');
      escribir(campoPorEtiqueta(capa(), 'Contado en Tarjeta'), '5');
      await asentar(m.f);
    },
    envio: '[data-cerrar-turno]',
    escritura: { metodo: 'POST', url: `${POS}/turnos/t-1/corte` },
    verificar: (c) => {
      expect(c['corteId']).toEqual(expect.any(String));
      expect(c['version']).toBe(TURNO_ABIERTO.version);
    },
  },
  {
    nombre: 'aplicar saldo a favor',
    async montar() {
      const ctl = configurarVen();
      await conSesion(ctl, permisos('pos.cobro.registrar', 'fin.abono.registrar'));
      const f = TestBed.createComponent(Anfitrion);
      f.detectChanges();
      return { f, ctl, el: document.body };
    },
    abridor: () => {
      const b = abridorSaldo();
      abridores.push(b);
      return b;
    },
    async alAbrir(m) {
      const doc = await vi.waitFor(() => m.ctl.expectOne(`${VEN}/documentos/doc-1`), {
        timeout: 10000,
      });
      doc.flush(DOC_SALDO);
      m.ctl.expectOne((r) => r.url.endsWith('/fin/saldos-favor')).flush(SALDO);
      await asentar(m.f);
    },
    contenedor: enSuperposicion,
    async llenar() {
      escribir(campoPorEtiqueta(capa(), 'Importe a aplicar'), '80.50');
      await esperarMs(0);
    },
    envio: '[data-aplicar]',
    escritura: { metodo: 'POST', url: `${VEN}/documentos/doc-1/aplicar-saldo-favor` },
    verificar: (c) =>
      expect(c).toEqual({ aplicacionId: expect.any(String), importe: 80.5, version: 4 }),
  },
  {
    nombre: 'cancelación de venta con reembolso',
    montar: () => montarPanelDeDocumento('cancelacion'),
    contenedor: (m) => m.el,
    async llenar() {
      /* el motivo ya viene elegido al montar */
    },
    envio: '[data-cancelar-venta]',
    escritura: { metodo: 'POST', url: REEMBOLSOS },
    verificar: (c) => expect(Array.isArray(c['reembolsos'])).toBe(true),
  },
  {
    nombre: 'devolución con reembolso',
    montar: () => montarPanelDeDocumento('devolucion'),
    contenedor: (m) => m.el,
    async llenar() {
      /* la cantidad y el motivo ya vienen capturados al montar */
    },
    envio: '[data-registrar]',
    escritura: { metodo: 'POST', url: REEMBOLSOS },
    verificar: (c) => expect(Array.isArray(c['reembolsos'])).toBe(true),
  },
];

describe('Teclado completo en los formularios de dinero de Ventas y Caja (IT-919; diseno-interfaz.md §7 y §9, NFR-USA-01)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    for (const b of abridores) b.remove();
    abridores = [];
    restaurar();
    localStorage.clear();
  });

  /** Monta, y si hay botón que abre, lo enfoca, lo pulsa y responde lo que el formulario pide. */
  async function abrir(c: Caso) {
    const m = await c.montar();
    let abridor: HTMLElement | undefined;
    if (c.abridor) {
      abridor = c.abridor(m);
      expect(abridor.tagName, 'el botón que abre debe ser un BUTTON nativo').toBe('BUTTON');
      abridor.focus();
      abridor.click();
      await asentar(m.f);
      await c.alAbrir?.(m);
      await asentar(m.f);
    }
    const contenedor = c.contenedor(m);
    expect(contenedor, `«${c.nombre}» no se abrió`).not.toBeNull();
    return { m, abridor, contenedor: contenedor! };
  }

  for (const c of CASOS) {
    it(
      `${c.nombre}: control nativo, sin tabindex positivo, «Cancelar» antes del envío, envío último y axe limpio`,
      async () => {
        const { m, contenedor } = await abrir(c);
        // El envío puede estar deshabilitado hasta que se captura lo mínimo: se captura antes de medir el orden.
        await c.llenar(m);
        const envio = contenedor.querySelector(c.envio) as HTMLButtonElement | null;
        expect(envio, 'no hay botón de envío').not.toBeNull();
        expect(envio!.tagName, 'el envío debe ser un BUTTON nativo').toBe('BUTTON');
        const raiz = envio!.closest('form') ?? contenedor;
        const controles = Array.from(raiz.querySelectorAll<HTMLElement>(FOCALIZABLES));
        expect(controles.length).toBeGreaterThan(1);
        expect(controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0)).toBe(true);
        expect(raiz.querySelector('[onclick]')).toBeNull();
        // Ningún control operable sale del orden de Tab (los radios del segmentado usan tabindex móvil por diseño).
        const operables = Array.from(
          raiz.querySelectorAll<HTMLElement>(
            'button:not([disabled]):not([role="radio"]), input:not([disabled]), [role="combobox"]',
          ),
        );
        expect(operables.filter((x) => x.getAttribute('tabindex') === '-1')).toEqual([]);
        // M5: el envío es lo último; si hay «Cancelar», va antes que él.
        expect(controles[controles.length - 1], 'el envío debe ser el último de Tab').toBe(envio);
        const cancelar = controles.find((x) => x.textContent?.trim() === 'Cancelar');
        if (cancelar)
          expect(controles.indexOf(cancelar), '«Cancelar» va antes del envío').toBeLessThan(
            controles.indexOf(envio!),
          );
        expect(await violacionesAxe(contenedor)).toEqual([]);
      },
      TOPE,
    );

    if (c.abridor) {
      it(
        `${c.nombre}: Esc cierra sin escribir y el foco vuelve a quien lo abrió`,
        async () => {
          const { m, abridor, contenedor } = await abrir(c);
          esc(contenedor);
          await asentar(m.f);
          expect(c.contenedor(m), 'el formulario sigue abierto tras Esc').toBeNull();
          // M2: el foco vuelve en una tarea posterior; se espera por el estado.
          await vi.waitFor(() => expect(document.activeElement).toBe(abridor), { timeout: 10000 });
          m.ctl.expectNone((r) => r.method !== 'GET');
        },
        TOPE,
      );
    }

    it(
      `${c.nombre}: Enter dos veces produce una sola escritura con Idempotency-Key y lo capturado`,
      async () => {
        const { m, contenedor } = await abrir(c);
        await c.llenar(m);
        const envio = contenedor.querySelector(c.envio) as HTMLButtonElement;
        const form = envio.closest('form');
        // M3: la segunda pulsación no debe producir otra petición. En el formulario Enter es el evento `submit`; en el
        // panel sin formulario es el clic del botón nativo.
        const enter = () => (form ? form.requestSubmit() : envio.click());
        enter();
        enter();
        await asentar(m.f);
        const esperada = (r: { method: string; url: string }) =>
          r.method === c.escritura.metodo && r.url === c.escritura.url;
        const qs = await vi.waitFor(
          () => {
            const hallados = m.ctl.match(esperada);
            expect(hallados.length, 'no salió la escritura').toBeGreaterThan(0);
            return hallados;
          },
          { timeout: 10000 },
        );
        const q = qs[0]!;
        if (c.doblePeticionConocida) {
          for (const otra of qs) {
            expect(clave(otra), 'misma Idempotency-Key en el reintento').toBe(clave(q));
            expect(otra.request.body).toEqual(q.request.body);
          }
        } else expect(qs, 'Enter doble debe escribir una sola vez').toHaveLength(1);
        c.verificar(q.request.body as Record<string, unknown>);
        expect(clave(q), 'falta Idempotency-Key').toBeTruthy();
        for (const otra of qs.slice(1))
          otra.flush({ codigo: 'x', mensaje: 'x' }, { status: 422, statusText: 'x' });
        q.flush({ codigo: 'x', mensaje: 'x' }, { status: 422, statusText: 'x' });
        await asentar(m.f);
        m.ctl.expectNone((r) => r.method === c.escritura.metodo && r.url === c.escritura.url);
        m.ctl.verify();
      },
      TOPE,
    );
  }
});
