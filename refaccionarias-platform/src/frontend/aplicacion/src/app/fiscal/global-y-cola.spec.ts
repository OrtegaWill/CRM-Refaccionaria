import { TestRequest } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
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
import { permisos } from '../../pruebas/ter-cat';
import { ColaFiscal } from './cola-fiscal';
import { FacturaGlobal } from './factura-global';
import { rutasFiscalDeAdministracion } from './rutas';

const F = `${API}/fis`;
const PROPUESTA_URL = `${F}/globales/propuesta?desde=2026-11-01&hasta=2026-11-30`;

// Datos inventados.
const PREPARACION = {
  lista: true,
  faltantes: [],
  cola: { detenida: false, pendientes: 0, porConfirmar: 0 },
  avisos: [
    {
      codigo: 'fis.global.plazo_vencido',
      mensaje: 'Venció el plazo de la global de noviembre.',
      desde: '2026-11-01',
      hasta: '2026-11-30',
      vencido: true,
    },
  ],
};
const PROPUESTA = {
  periodicidad: 'mensual',
  desde: '2026-11-01',
  hasta: '2026-11-30',
  cerrado: true,
  documentos: 3,
  total: 0.3,
  partes: 1,
  formaPago: 'P-1',
  excluidos: [{ documentoId: 'd-9', folio: 'V-009', motivo: 'fis.global.a_credito' }],
};
const PARTE = { id: 'g-1', serie: 'G', folio: '000001', total: 0.3, estado: 'pendiente' };

async function montar<T>(tipo: Type<T>, p: readonly string[]) {
  const ctl = configurar([], { banderas: { fis: true } } as never);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(tipo);
  await asentar(f);
  const historial = ctl.match((r) => r.method === 'GET' && r.url === `${F}/globales`);
  for (const h of historial) h.flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  return { ctl, el, ver: () => asentar(f) };
}

async function conPropuesta(preparacion: object = PREPARACION, propuesta: object = PROPUESTA) {
  const m = await montar(FacturaGlobal, ['fis.global.emitir']);
  m.ctl.expectOne(`${F}/preparacion`).flush(preparacion);
  await m.ver();
  m.ctl.expectOne(PROPUESTA_URL).flush(propuesta);
  await m.ver();
  return m;
}

type Montaje = Awaited<ReturnType<typeof conPropuesta>>;

async function emitir(m: Montaje): Promise<TestRequest> {
  boton(m.el, 'Emitir factura global')!.click();
  await m.ver();
  return m.ctl.expectOne({ method: 'POST', url: `${F}/globales` });
}

const clave = (p: TestRequest) => p.request.headers.get('Idempotency-Key');
const texto = (el: HTMLElement, s: string) => el.querySelector(s)?.textContent ?? '';

describe('Factura global (IT-118; US-FIS-004, SPEC-FIS-001 §6.1 puntos 6 y 12)', () => {
  afterEach(limpiar);

  it('BR-FIS-001: toma el periodo del aviso, lista las excluidas con motivo y emite lo propuesto', async () => {
    const m = await conPropuesta();
    expect(texto(m.el, '[data-aviso]')).toContain('Venció el plazo');
    expect(texto(m.el, '[data-excluida]')).toContain('V-009: Venta a crédito.');
    expect(await violacionesAxe(m.el)).toEqual([]);
    const p = await emitir(m);
    expect(p.request.body).toEqual({
      globalId: expect.stringMatching(/^[0-9a-f-]{36}$/),
      desde: '2026-11-01',
      hasta: '2026-11-30',
      totalEsperado: 0.3,
      documentosEsperados: 3,
    });
    expect(clave(p)).toBeTruthy();
    p.flush({ globalId: 'g-1', yaExistia: false, partes: [PARTE] });
    await m.ver();
    m.ctl.expectOne(`${F}/preparacion`).flush({ ...PREPARACION, avisos: [] });
    await m.ver();
    // IT-120: al emitir se vuelve a leer el historial.
    m.ctl
      .expectOne((r) => r.method === 'GET' && r.url === `${F}/globales`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await m.ver();
    expect(texto(m.el, '[data-emitida]')).toContain('en cola');
    expect(texto(m.el, '[data-parte]')).toContain('G000001');
    m.ctl.verify();
  });

  it('diseño 2026-12: las cifras de la propuesta van como indicadores y las fechas llevan calendario', async () => {
    const m = await conPropuesta();
    const cifras = [...m.el.querySelectorAll('[data-indicadores-global] .indicador .titulo')].map(
      (e) => e.textContent?.trim(),
    );
    expect(cifras).toEqual(['Ventas que entran', 'Total', 'Comprobantes']);
    expect(texto(m.el, '[data-documentos]')).toBe('3');
    expect(m.el.querySelectorAll('app-campo-fecha').length).toBe(2);
    escribir(campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)'), '2026-11');
    await m.ver();
    expect(m.el.textContent).toContain('Escribe la fecha como AAAA-MM-DD.');
  });

  it('BR-FIS-002: con la respuesta perdida solo se repite el mismo cuerpo con la misma clave', async () => {
    const m = await conPropuesta();
    const primero = await emitir(m);
    primero.error(new ProgressEvent('error'), { status: 0 });
    await m.ver();
    expect(boton(m.el, 'Emitir factura global')!.disabled).toBe(true);
    expect(boton(m.el, 'Ver propuesta')!.disabled).toBe(true);
    for (const status of [500, 403]) {
      boton(m.el, 'Repetir el mismo envío')!.click();
      await m.ver();
      const p = m.ctl.expectOne(`${F}/globales`);
      expect(p.request.body).toEqual(primero.request.body);
      expect(clave(p)).toBe(clave(primero));
      p.flush({}, { status, statusText: 'x' });
      await m.ver();
      expect(m.el.querySelector('[data-sin-respuesta]')).not.toBeNull();
    }
  });

  it('409 propuesta desactualizada: muestra la nueva y confirmar usa otro identificador y otra clave', async () => {
    const m = await conPropuesta();
    const primero = await emitir(m);
    primero.flush(
      {
        codigo: 'fis.global.propuesta_desactualizada',
        propuesta: { ...PROPUESTA, documentos: 2, total: 0.2 },
      },
      { status: 409, statusText: 'x' },
    );
    await m.ver();
    expect(texto(m.el, '[data-error]')).toContain('cambiaron');
    expect(texto(m.el, '[data-documentos]')).toContain('2');
    const segundo = await emitir(m);
    expect(segundo.request.body.totalEsperado).toBe(0.2);
    expect(segundo.request.body.globalId).not.toBe(primero.request.body.globalId);
    expect(clave(segundo)).not.toBe(clave(primero));
  });

  it('con faltantes, periodo abierto o nada que facturar no se emite', async () => {
    const m = await conPropuesta({
      ...PREPARACION,
      lista: false,
      faltantes: [{ codigo: 'emisor', mensaje: 'Falta el emisor.' }],
    });
    expect(texto(m.el, '[data-faltantes]')).toContain('Falta el emisor.');
    expect(boton(m.el, 'Emitir factura global')!.disabled).toBe(true);
    escribir(campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)'), '1,5');
    await m.ver();
    boton(m.el, 'Ver propuesta')!.click();
    await m.ver();
    expect(texto(m.el, '[data-error]')).toContain('AAAA-MM-DD');
    m.ctl.verify();
  });

  it('sin permiso no pide nada', async () => {
    const m = await montar(FacturaGlobal, ['fis.comprobante.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso');
    m.ctl.verify();
  });
});

describe('Historial de globales (IT-120; SPEC-FIS-001 §6.1 punto 6)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  const GLOBAL = {
    id: 'g-7',
    tipo: 'global',
    estado: 'timbrado',
    requiereAtencion: false,
    serie: 'G',
    folio: '000007',
    fecha: '2026-12-01T08:30:00',
    total: 2417.63,
    documentos: [{ documentoId: 'd-1' }, { documentoId: 'd-2' }],
  };

  async function historial(p: readonly string[]) {
    const ctl = configurar([], { banderas: { fis: true } } as never);
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(FacturaGlobal);
    await asentar(f);
    ctl.expectOne(`${F}/preparacion`).flush({ ...PREPARACION, avisos: [] });
    ctl
      .expectOne(`${F}/globales?pagina=1&tamano=50`)
      .flush({ datos: [GLOBAL], pagina: 1, tamano: 50, total: 1 });
    await asentar(f);
    await asentar(f);
    return f.nativeElement as HTMLElement;
  }

  it('lista las globales de la sucursal y sin permiso de consulta no ofrece el detalle', async () => {
    const el = await historial(['fis.global.emitir']);
    for (const t of ['G000007', '2026-12-01 08:30', '2,417.63', 'Timbrada'])
      expect(el.textContent).toContain(t);
    expect(el.querySelector('[aria-label="Ver global G000007"]')).toBeNull();
  });

  it('con permiso de consulta ofrece el detalle', async () => {
    const el = await historial(['fis.global.emitir', 'fis.comprobante.consultar']);
    expect(el.querySelector('[aria-label="Ver global G000007"]')).not.toBeNull();
  });
});

describe('Cola y pendientes (IT-118; SPEC-FIS-001 §6.1 puntos 6, 8 y 17)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  const ENTRADA = {
    comprobanteId: 'f-1',
    serie: 'F',
    folio: '000001',
    receptorNombre: 'CLIENTE FICTICIO',
    total: 10,
    operacion: 'timbrar',
    estado: 'porConfirmar',
    estadoComprobante: 'porConfirmar',
    requiereAtencion: false,
    intentos: 1,
    proximoEn: '2026-12-04T10:00:00Z',
    creadoEn: '2026-12-04T09:00:00Z',
  };
  const COLA = {
    datos: [ENTRADA],
    pagina: 1,
    tamano: 50,
    total: 1,
    detenida: true,
    motivo: 'Cuenta sin timbres',
  };

  async function cola(p: readonly string[]) {
    const m = await montar(ColaFiscal, p);
    m.ctl.expectOne(`${F}/preparacion`).flush({ ...PREPARACION, avisos: [] });
    m.ctl.expectOne(`${F}/cola?pagina=1&tamano=50`).flush(COLA);
    await m.ver();
    return m;
  }

  it('muestra qué espera y por qué; reanudar perdido se repite con la misma versión y clave', async () => {
    const m = await cola([
      'fis.comprobante.consultar',
      'fis.emisor.administrar',
      'fis.global.emitir',
    ]);
    expect(m.el.textContent).toContain('Se envió y falta confirmar');
    expect(texto(m.el, '[data-detenida]')).toContain('Cuenta sin timbres');
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Reanudar')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/emisor`).flush({ version: 7 });
    await m.ver();
    const primero = m.ctl.expectOne(`${F}/cola/reanudar`);
    expect(primero.request.body).toEqual({ version: 7 });
    primero.error(new ProgressEvent('error'), { status: 0 });
    await m.ver();
    boton(m.el, 'Repetir el mismo envío')!.click();
    await m.ver();
    const segundo = m.ctl.expectOne(`${F}/cola/reanudar`);
    expect(segundo.request.body).toEqual({ version: 7 });
    expect(clave(segundo)).toBe(clave(primero));
  });

  it('409 de versión obsoleta: suelta el envío, relee y el siguiente usa la versión nueva', async () => {
    const m = await cola(['fis.comprobante.consultar', 'fis.emisor.administrar']);
    boton(m.el, 'Reanudar')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/emisor`).flush({ version: 7 });
    await m.ver();
    const primero = m.ctl.expectOne(`${F}/cola/reanudar`);
    primero.flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.ver();
    m.ctl.expectOne(`${F}/preparacion`).flush({ ...PREPARACION, avisos: [] });
    m.ctl.expectOne(`${F}/cola?pagina=1&tamano=50`).flush(COLA);
    await m.ver();
    expect(boton(m.el, 'Repetir el mismo envío')).toBeFalsy();
    boton(m.el, 'Reanudar')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/emisor`).flush({ version: 8 });
    await m.ver();
    const segundo = m.ctl.expectOne(`${F}/cola/reanudar`);
    expect(segundo.request.body).toEqual({ version: 8 });
    expect(clave(segundo)).not.toBe(clave(primero));
  });

  it('ventas sin comprobante del periodo, con su motivo; sin permiso de emisor no hay «Reanudar»', async () => {
    const m = await cola(['fis.comprobante.consultar', 'fis.global.emitir']);
    expect(boton(m.el, 'Reanudar')).toBeFalsy();
    escribir(campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)'), '2026-11-01');
    escribir(campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)'), '2026-11-30');
    await m.ver();
    boton(m.el, 'Buscar ventas')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/documentos-sin-comprobante?desde=2026-11-01&hasta=2026-11-30`).flush({
      datos: [
        {
          documentoId: 'd-9',
          folio: 'V-009',
          fechaLocal: '2026-11-03',
          total: 5,
          motivo: 'fis.global.a_credito',
        },
      ],
    });
    await m.ver();
    expect(texto(m.el, '[data-venta]')).toContain('Venta a crédito.');
  });

  it('diseño 2026-12: las fechas de ventas sin comprobante llevan calendario y avisan si están mal escritas', async () => {
    const m = await cola(['fis.comprobante.consultar', 'fis.global.emitir']);
    expect(m.el.querySelectorAll('app-campo-fecha').length).toBe(2);
    escribir(campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)'), '30/11/2026');
    await m.ver();
    expect(m.el.textContent).toContain('Escribe la fecha como AAAA-MM-DD.');
    escribir(campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)'), '2026-11-30');
    await m.ver();
    expect(m.el.textContent).not.toContain('Escribe la fecha como AAAA-MM-DD.');
  });

  it('«Facturar» desde las ventas sin comprobante abre el diálogo de esa venta', async () => {
    const m = await cola(['fis.comprobante.consultar', 'fis.global.emitir', 'fis.factura.emitir']);
    escribir(campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)'), '2026-11-01');
    escribir(campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)'), '2026-11-30');
    await m.ver();
    boton(m.el, 'Buscar ventas')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/documentos-sin-comprobante?desde=2026-11-01&hasta=2026-11-30`).flush({
      datos: [{ documentoId: 'd-9', folio: 'V-009', fechaLocal: '2026-11-03', total: 5 }],
    });
    await m.ver();
    boton(m.el, 'Facturar')!.click();
    await m.ver();
    expect(document.querySelector('app-facturar-dialogo')).toBeTruthy();
    m.ctl.expectOne(`${API}/ven/documentos/d-9`);
  });
});

describe('Rutas de global y cola (IT-118)', () => {
  it('son perezosas y van detrás de la bandera fis', () => {
    for (const path of ['factura-global', 'cola-fiscal']) {
      const r = rutasFiscalDeAdministracion.find((x) => x.path === path)!;
      expect(r.canMatch).toHaveLength(1);
      expect(r.loadComponent).toBeTruthy();
      expect(r.component).toBeUndefined();
    }
  });
});
