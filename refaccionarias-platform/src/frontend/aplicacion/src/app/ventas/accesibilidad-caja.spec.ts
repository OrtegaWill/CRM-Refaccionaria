import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
import { vi } from 'vitest';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  configurar,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { ANA, pagina, permisos } from '../../pruebas/ter-cat';
import {
  FORMAS_URL,
  MOTIVOS_URL,
  PERMISOS_DE_CAJA,
  POS,
  TURNO_ABIERTO,
  VEN,
  configurarVen,
} from '../../pruebas/ven';
import { AnticipoDetalle } from './anticipo-detalle';
import {
  DialogoDeAjuste,
  DialogoDeCliente,
  DialogoDeEspera,
  DialogoDeFaltantes,
} from './dialogos-venta';
import { Documentos } from './documentos';
import { Pendientes } from './pendientes';
import { TurnoActual } from './turno-actual';

/**
 * Accesibilidad de los diálogos y paneles de Ventas y Caja (IT-1034; diseno-interfaz.md §4 y §9). Por pieza: axe limpio,
 * foco inicial dentro, nombre accesible, Esc cierra y devuelve el foco a quien abrió, y Esc con una captura a medias no la
 * pierde sin avisar. En un estado con datos y en uno con error del servidor, cuyo mensaje se anuncia (`role="alert"`).
 * Sin esperas fijas: el foco y las peticiones se esperan por estado. Datos ficticios; sin cambios de producto.
 *
 * Quedan fuera: el comprobante de abono (comprobante-abono.spec.ts prueba solo el texto impreso, `textoDeComprobante`; no
 * es un diálogo propio, se muestra en el diálogo genérico de comprobante). Los casos «…Conocido» documentan el
 * comportamiento de hoy cuando no es el correcto.
 */
const TOPE = 30000;
const ESPERA = { timeout: 10000 };
const ERROR_503 = { status: 503, statusText: 'x' };

type Estado = 'datos' | 'error';
interface Abierto {
  f: ComponentFixture<unknown>;
  ctl: HttpTestingController;
  abridor: HTMLElement;
}
interface Pieza {
  nombre: string;
  /** Abre la pieza desde un botón enfocado y responde lo que pide al abrirse. */
  abrir(estado: Estado): Promise<Abierto>;
  /**
   * Violaciones de axe que hoy tiene el estado con datos (defecto conocido). El caso se nombra «…Conocido» y comprueba
   * exactamente estas; lo correcto es una lista vacía.
   */
  axeConocido?: readonly string[];
  /** Selector del mensaje de error en el estado `error`; `null` si la pieza no tiene estado de error. */
  error: string | null;
  /** Qué pasa con Esc tras una captura a medias. */
  sucio:
    | { tipo: 'pregunta'; ensuciar(m: Abierto): Promise<() => void> }
    | { tipo: 'conocido'; que: string; ensuciar(m: Abierto): Promise<void> }
    | { tipo: 'sin-captura' };
}

const superficie = () =>
  capa()?.querySelector('.ui-dialogo, .ui-panel-lateral') as HTMLElement | null;
const dialogoDe = (s: HTMLElement) => s.querySelector('[role="dialog"]') as HTMLElement;
const confirmacion = () => capa()?.querySelector('[role="alertdialog"]') as HTMLElement | null;

function nombreAccesible(d: Element): string {
  const etiqueta = d.getAttribute('aria-label')?.trim();
  if (etiqueta) return etiqueta;
  return (d.getAttribute('aria-labelledby') ?? '')
    .split(/\s+/)
    .filter(Boolean)
    .map((id) => document.getElementById(id)?.textContent ?? '')
    .join(' ')
    .trim();
}

function esc(): void {
  const s = superficie();
  const destino = s && s.contains(document.activeElement) ? document.activeElement! : s!;
  destino.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
  );
}

async function pulsarAbridor(f: ComponentFixture<unknown>, abridor: HTMLElement): Promise<void> {
  expect(abridor.tagName, 'quien abre debe ser un BUTTON nativo').toBe('BUTTON');
  abridor.focus();
  abridor.click();
  await asentar(f);
}

// ---- Abridor nativo para los diálogos que abre una pantalla pesada (venta de mostrador, anticipos) ----
@Component({ selector: 'app-anfitrion-de-accesibilidad', template: '' })
class Anfitrion {}
let abridores: HTMLElement[] = [];
function abridorNativo(texto: string, abrir: (s: SuperposicionServicio) => void): HTMLElement {
  const b = document.createElement('button');
  b.type = 'button';
  b.textContent = texto;
  b.addEventListener('click', () => abrir(TestBed.inject(SuperposicionServicio)));
  document.body.appendChild(b);
  abridores.push(b);
  return b;
}
async function conAnfitrion(
  ctl: HttpTestingController,
  texto: string,
  abrir: (s: SuperposicionServicio) => void,
): Promise<Abierto> {
  const f = TestBed.createComponent(Anfitrion);
  f.detectChanges();
  const abridor = abridorNativo(texto, abrir);
  await pulsarAbridor(f, abridor);
  return { f, ctl, abridor };
}

// ---- Saldo a favor (lo abre «Pendientes de cobro») ----
const PENDIENTE = {
  documentoTipo: 'ven.documento',
  documentoId: 'doc-1',
  folio: 'A-000777',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-2', nombre: 'Vendedor de prueba' },
  total: 500,
  saldoPorPagar: 500,
  creadoEn: '2026-12-02T09:30:00-06:00',
  origenTipo: 'ven.documento',
};
const DOC_SALDO = {
  id: 'doc-1',
  folio: 'A-000777',
  estado: 'confirmado',
  moneda: 'MXN',
  saldoPorPagar: 500,
  version: 4,
  lineas: [],
};
const SALDOS = { datos: [], pagina: 1, tamano: 1, total: 1, saldoTotal: 120 };

async function abrirSaldoFavor(estado: Estado): Promise<Abierto> {
  const ctl = configurarVen();
  await conSesion(ctl, permisos('ven.venta.crear', 'pos.cobro.registrar', 'fin.abono.registrar'));
  const f = TestBed.createComponent(Pendientes);
  f.detectChanges();
  ctl.expectOne(`${POS}/pendientes-cobro?pagina=1&tamano=50`).flush(pagina([PENDIENTE]));
  await asentar(f);
  const abridor = boton(f.nativeElement as HTMLElement, 'Aplicar saldo a favor a A-000777')!;
  await pulsarAbridor(f, abridor);
  const doc = await vi.waitFor(() => ctl.expectOne(`${VEN}/documentos/doc-1`), ESPERA);
  if (estado === 'error') doc.flush({}, ERROR_503);
  else doc.flush(DOC_SALDO);
  for (const q of ctl.match((r) => r.url.endsWith('/fin/saldos-favor'))) q.flush(SALDOS);
  await asentar(f);
  return { f, ctl, abridor };
}

// ---- Cancelación (panel dentro del detalle del documento, en Ventas > Documentos) ----
const DOC = {
  id: 'doc-1',
  folio: 'A-000123',
  estado: 'confirmado',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  moneda: 'MXN',
  total: 306.24,
  saldoPorPagar: 0,
  aCredito: false,
  creadoEn: '2026-12-02T09:30:00-06:00',
  version: 3,
  lineas: [],
};
const DETALLE = {
  ...DOC,
  subtotal: 264,
  descuentoTotal: 0,
  impuestos: 42.24,
  importeACredito: 0,
  preciosConImpuesto: false,
};
const MOTIVO_CANCELACION = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  tipo: 'cancelacionVenta',
  activo: true,
};
const EFECTIVO = {
  pagoId: 'pg-1',
  formaPagoId: 'f-1',
  descripcion: 'Efectivo',
  importe: 306.24,
  cambio: 0,
  reembolsado: 0,
  reembolsable: 306.24,
};
const PAGOS = `${POS}/reembolsos/pagos-reembolsables`;

async function abrirCancelacion(estado: Estado): Promise<Abierto> {
  const ctl = configurar([], { banderas: { venPos: true, devoluciones: true, anticipos: true } });
  await conSesion(ctl, permisos('ven.venta.crear', 'ven.venta.cancelar', 'pos.cobro.registrar'));
  const f = TestBed.createComponent(Documentos);
  f.detectChanges();
  ctl.expectOne(`${VEN}/documentos?pagina=1&tamano=50`).flush(pagina([DOC]));
  await asentar(f);
  const abridor = boton(f.nativeElement as HTMLElement, 'Ver documento A-000123')!;
  await pulsarAbridor(f, abridor);
  ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DETALLE);
  await asentar(f);
  (capa().querySelector('[data-cancelar]') as HTMLButtonElement).click();
  await asentar(f);
  const motivos = await vi.waitFor(() => ctl.expectOne((r) => r.url === MOTIVOS_URL), ESPERA);
  motivos.flush(pagina([MOTIVO_CANCELACION]));
  const pagos = await vi.waitFor(() => ctl.expectOne((r) => r.url === PAGOS), ESPERA);
  if (estado === 'error') pagos.flush({}, ERROR_503);
  else pagos.flush({ pagos: [EFECTIVO], turnoActual: { abierto: true, deDiaAnterior: false } });
  for (const q of ctl.match((r) => r.url === FORMAS_URL))
    q.flush(pagina([{ id: 'f-1', clave: 'EFE', requiereReferencia: false }]));
  await asentar(f);
  expect(capa().querySelector('app-cancelacion-panel')).not.toBeNull();
  return { f, ctl, abridor };
}

// ---- Retiro de caja (diálogo «Movimiento de caja» de Caja > Turno actual) ----
const MOTIVO_CAJA = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  activo: true,
  tipo: 'movimientoCaja',
};

async function abrirRetiro(estado: Estado): Promise<Abierto> {
  const ctl = configurar([], { banderas: { venPos: true } });
  await conSesion(ctl, permisos(...PERMISOS_DE_CAJA, 'pos.movimiento.autorizar_retiro'));
  const f = TestBed.createComponent(TurnoActual);
  f.detectChanges();
  ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  ctl.expectOne((r) => r.url === `${POS}/turnos/t-1/movimientos`).flush(pagina([]));
  await asentar(f);
  const abridor = (f.nativeElement as HTMLElement).querySelector(
    '[data-movimiento]',
  ) as HTMLElement;
  await pulsarAbridor(f, abridor);
  const motivos = await vi.waitFor(() => {
    const qs = ctl.match((r) => r.url === MOTIVOS_URL);
    expect(qs.length).toBeGreaterThan(0);
    return qs;
  }, ESPERA);
  for (const q of motivos)
    if (estado === 'error') q.flush({}, ERROR_503);
    else q.flush(pagina([MOTIVO_CAJA], 200));
  await asentar(f);
  return { f, ctl, abridor };
}

// ---- Anticipo (detalle que abre Ventas > Anticipos) ----
const ANTICIPO = {
  id: 'an-1',
  folio: 'AN-000001',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  importe: 500,
  aplicado: 100,
  devuelto: 0,
  saldo: 400,
  estado: 'vigente',
  moneda: 'MXN',
  version: 2,
  creadoEn: '2026-12-03T10:00:00-06:00',
  aplicaciones: [],
};

async function abrirAnticipo(estado: Estado): Promise<Abierto> {
  const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
  await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
  const m = await conAnfitrion(ctl, 'Ver anticipo AN-000001', (s) =>
    s.abrirDialogo(AnticipoDetalle, {
      titulo: 'Anticipo AN-000001',
      datos: { anticipoId: 'an-1' },
      ancho: 'amplio',
    }),
  );
  const motivos = await vi.waitFor(() => ctl.expectOne((r) => r.url === MOTIVOS_URL), ESPERA);
  motivos.flush(pagina([{ ...MOTIVO_CANCELACION, tipo: 'devolucionAnticipo' }]));
  const anticipo = await vi.waitFor(() => ctl.expectOne(`${VEN}/anticipos/an-1`), ESPERA);
  if (estado === 'error') {
    anticipo.flush({}, ERROR_503);
  } else {
    anticipo.flush(ANTICIPO);
    const pagos = await vi.waitFor(() => ctl.expectOne((r) => r.url === PAGOS), ESPERA);
    pagos.flush({
      pagos: [{ ...EFECTIVO, importe: 500, reembolsable: 500 }],
      turnoActual: { abierto: true, deDiaAnterior: false },
    });
    for (const q of ctl.match((r) => r.url === FORMAS_URL))
      q.flush(pagina([{ id: 'f-1', clave: 'EFE', requiereReferencia: false }]));
  }
  await asentar(m.f);
  return m;
}

// ---- Diálogos de la venta de mostrador (abiertos con los mismos títulos que usa venta-mostrador.ts) ----
const TERCEROS = '/api/v1/ter/terceros';
const ESPERA_URL = `${POS}/ventas-espera`;
const VENTA_EN_ESPERA = {
  id: 've-1',
  etiqueta: 'Etiqueta de prueba',
  lineas: [{}],
  cliente: null,
  creadaPor: { id: 'u', nombre: 'Vendedora de prueba' },
  creadaEn: '2026-12-02T09:00:00-06:00',
};

async function sesionDeVenta(): Promise<HttpTestingController> {
  const ctl = configurar([], { banderas: { venPos: true } });
  await conSesion(ctl, permisos('ven.venta.crear'));
  return ctl;
}

async function abrirCliente(estado: Estado): Promise<Abierto> {
  const ctl = await sesionDeVenta();
  const m = await conAnfitrion(ctl, 'Elegir cliente', (s) =>
    s.abrirDialogo(DialogoDeCliente, { titulo: 'Cliente' }),
  );
  escribir(capa().querySelector('ui-busqueda input'), 'Prueba');
  const q = await vi.waitFor(() => ctl.expectOne((r) => r.url === TERCEROS), ESPERA);
  if (estado === 'error') q.flush({}, ERROR_503);
  else q.flush(pagina([{ ...ANA, id: 't-prueba', nombre: 'Cliente de prueba' }]));
  await asentar(m.f);
  return m;
}

async function abrirAjuste(estado: Estado): Promise<Abierto> {
  const ctl = await sesionDeVenta();
  const m = await conAnfitrion(ctl, 'Descuento o precio', (s) =>
    s.abrirDialogo(DialogoDeAjuste, {
      titulo: 'Descuento o precio a mano',
      datos: {
        nombre: 'Producto de prueba',
        puedeDescuento: true,
        puedePrecio: true,
        descuentoManual: 10,
      },
    }),
  );
  if (estado === 'error') {
    // Sin servidor: el error que se anuncia es el de validación del campo.
    escribir(campoPorEtiqueta(capa(), 'Descuento (%)'), 'abc');
    await asentar(m.f);
    (capa().querySelector('app-dialogo-ajuste form') as HTMLFormElement).requestSubmit();
    await asentar(m.f);
  }
  return m;
}

async function abrirFaltantes(): Promise<Abierto> {
  const ctl = await sesionDeVenta();
  return conAnfitrion(ctl, 'Cobrar', (s) =>
    s.abrirDialogo(DialogoDeFaltantes, {
      titulo: 'Productos sin existencia suficiente',
      datos: {
        lineas: [
          {
            lineaId: 'l-1',
            conceptoId: 'c-1',
            nombre: 'Producto de prueba',
            solicitada: 3,
            disponible: 1,
          },
        ],
      },
      ancho: 'amplio',
    }),
  );
}

async function abrirEspera(estado: Estado): Promise<Abierto> {
  const ctl = await sesionDeVenta();
  const m = await conAnfitrion(ctl, 'Ventas en espera', (s) =>
    s.abrirDialogo(DialogoDeEspera, { titulo: 'Ventas en espera', ancho: 'amplio' }),
  );
  const q = await vi.waitFor(() => ctl.expectOne((r) => r.url === ESPERA_URL), ESPERA);
  if (estado === 'error') q.flush({}, ERROR_503);
  else q.flush(pagina([VENTA_EN_ESPERA]));
  await asentar(m.f);
  return m;
}

const PIEZAS: Pieza[] = [
  {
    nombre: 'saldo a favor (saldo-favor-dialogo)',
    abrir: abrirSaldoFavor,
    error: '[data-error-saldo]',
    sucio: {
      tipo: 'conocido',
      que: 'un importe escrito',
      async ensuciar(m) {
        escribir(campoPorEtiqueta(capa(), 'Importe a aplicar'), '80');
        await asentar(m.f);
      },
    },
  },
  {
    nombre: 'cancelación de venta (cancelacion-panel)',
    abrir: abrirCancelacion,
    // Defecto conocido (cancelacion-panel.ts:172): «Reembolso en caja» es un <h4> bajo el <h2> del panel; debería ser
    // <h3> (los niveles de encabezado suben de uno en uno).
    axeConocido: ['heading-order: Heading levels should only increase by one'],
    error: '[data-error-pagos]',
    sucio: {
      tipo: 'pregunta',
      async ensuciar(m) {
        escribir(campoPorEtiqueta(capa(), 'Observaciones (opcional)'), 'Nota de prueba');
        await asentar(m.f);
        return () =>
          expect(campoPorEtiqueta(capa(), 'Observaciones (opcional)')?.value).toBe(
            'Nota de prueba',
          );
      },
    },
  },
  {
    nombre: 'retiro de caja (movimiento del turno)',
    abrir: abrirRetiro,
    error: 'ui-aviso[data-tono="peligro"]',
    sucio: {
      tipo: 'pregunta',
      async ensuciar(m) {
        escribir(campoPorEtiqueta(capa(), 'Importe'), '200');
        await asentar(m.f);
        return () => expect(campoPorEtiqueta(capa(), 'Importe')?.value).toBe('200');
      },
    },
  },
  {
    nombre: 'detalle de anticipo (anticipo-detalle)',
    abrir: abrirAnticipo,
    error: '[data-error-anticipo]',
    sucio: {
      tipo: 'conocido',
      que: 'un importe a devolver escrito',
      async ensuciar(m) {
        escribir(campoPorEtiqueta(capa(), 'Importe a devolver'), '100');
        await asentar(m.f);
      },
    },
  },
  {
    nombre: 'cliente de la venta (DialogoDeCliente)',
    abrir: abrirCliente,
    error: '[data-error-clientes]',
    // Lo único que se escribe es la búsqueda: no es una captura que se guarde.
    sucio: { tipo: 'sin-captura' },
  },
  {
    nombre: 'descuento o precio a mano (DialogoDeAjuste)',
    abrir: abrirAjuste,
    error: 'app-dialogo-ajuste ui-campo .error',
    sucio: {
      tipo: 'conocido',
      que: 'un descuento escrito',
      async ensuciar(m) {
        escribir(campoPorEtiqueta(capa(), 'Descuento (%)'), '15');
        await asentar(m.f);
      },
    },
  },
  {
    nombre: 'productos sin existencia (DialogoDeFaltantes)',
    abrir: () => abrirFaltantes(),
    // No llama al servidor ni valida con mensaje: no tiene estado de error.
    error: null,
    sucio: {
      tipo: 'conocido',
      que: 'una decisión elegida',
      async ensuciar(m) {
        (capa().querySelector('input[type="radio"]') as HTMLInputElement).click();
        await asentar(m.f);
      },
    },
  },
  {
    nombre: 'ventas en espera (DialogoDeEspera)',
    abrir: abrirEspera,
    error: '[data-error-lista-espera]',
    // Solo lista y recupera: no hay captura (la recuperación en vuelo ya la cubre dialogos-venta.spec.ts).
    sucio: { tipo: 'sin-captura' },
  },
];

describe('Accesibilidad de los diálogos y paneles de Ventas y Caja (IT-1034; diseno-interfaz.md §4 y §9)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    // Incluye la geometría (offsetWidth) que el CDK necesita para atrapar el foco en jsdom.
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    for (const b of abridores) b.remove();
    abridores = [];
    restaurar();
    localStorage.clear();
  });

  for (const p of PIEZAS) {
    const axe = p.axeConocido
      ? `axe con ${p.axeConocido.length} violación conocida (defecto conocido) Conocido`
      : 'axe limpio';
    it(
      `${p.nombre}, con datos: foco inicial dentro, nombre accesible y ${axe}`,
      async () => {
        await p.abrir('datos');
        const s = superficie();
        expect(s, 'no se abrió').not.toBeNull();
        await vi.waitFor(() => expect(s!.contains(document.activeElement)).toBe(true), ESPERA);
        expect(nombreAccesible(dialogoDe(s!)), 'sin nombre accesible').not.toBe('');
        expect(await violacionesAxe(s!)).toEqual(p.axeConocido ?? []);
      },
      TOPE,
    );

    it(
      `${p.nombre}: Esc cierra sin escribir y el foco vuelve a quien lo abrió`,
      async () => {
        const m = await p.abrir('datos');
        esc();
        await asentar(m.f);
        await vi.waitFor(() => expect(superficie(), 'sigue abierto tras Esc').toBeNull(), ESPERA);
        await vi.waitFor(() => expect(document.activeElement).toBe(m.abridor), ESPERA);
        m.ctl.expectNone((r) => r.method !== 'GET');
      },
      TOPE,
    );

    if (p.error !== null) {
      const selector = p.error;
      it(
        `${p.nombre}, con error: el mensaje se anuncia (role="alert") y axe sigue limpio`,
        async () => {
          await p.abrir('error');
          const s = superficie()!;
          const mensaje = await vi.waitFor(() => {
            const e = s.querySelector(selector);
            expect(e, 'no se muestra el error').not.toBeNull();
            return e!;
          }, ESPERA);
          expect(
            mensaje.closest('[role="alert"], [aria-live="assertive"]'),
            'el error no se anuncia',
          ).not.toBeNull();
          expect(nombreAccesible(dialogoDe(s))).not.toBe('');
          expect(await violacionesAxe(s)).toEqual([]);
        },
        TOPE,
      );
    }

    const sucio = p.sucio;
    if (sucio.tipo === 'pregunta') {
      it(
        `${p.nombre}: Esc con una captura a medias pregunta y, si no se confirma, no pierde nada`,
        async () => {
          const m = await p.abrir('datos');
          const sigueIgual = await sucio.ensuciar(m);
          esc();
          await asentar(m.f);
          const pregunta = await vi.waitFor(() => {
            const c = confirmacion();
            expect(c, 'no preguntó antes de descartar').not.toBeNull();
            return c!;
          }, ESPERA);
          expect(superficie()).not.toBeNull();
          boton(pregunta, 'Cancelar')!.click();
          await asentar(m.f);
          await vi.waitFor(() => expect(confirmacion()).toBeNull(), ESPERA);
          expect(superficie(), 'se cerró sin confirmar').not.toBeNull();
          sigueIgual();
          m.ctl.expectNone((r) => r.method !== 'GET');
        },
        TOPE,
      );
    } else if (sucio.tipo === 'conocido') {
      // Defecto conocido: lo correcto es que Esc con una captura a medias pregunte antes de descartarla (como hacen la
      // cancelación y el movimiento de caja con guardarCierreDelPanel); hoy se cierra sin preguntar y se pierde.
      it(
        `${p.nombre}: Esc con ${sucio.que} lo descarta sin preguntar (defecto conocido) Conocido`,
        async () => {
          const m = await p.abrir('datos');
          await sucio.ensuciar(m);
          esc();
          await asentar(m.f);
          await vi.waitFor(() => expect(superficie()).toBeNull(), ESPERA);
          expect(confirmacion()).toBeNull();
          m.ctl.expectNone((r) => r.method !== 'GET');
        },
        TOPE,
      );
    }
  }
});
