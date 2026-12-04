import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { abrirComprobanteFiscal } from './comprobante-panel';
import { Facturas } from './facturas';

// Datos inventados: ninguna clave es del SAT ni de un negocio real.
const F = `${API}/fis`;
const UNO = `${F}/comprobantes/e-1`;
const REINTENTAR = `${UNO}/reintentar`;
const TODOS = ['fis.comprobante.consultar', 'fis.factura.emitir'];

const EGRESO = {
  id: 'e-1',
  tipo: 'egreso',
  estado: 'rechazado',
  requiereAtencion: false,
  ambiente: 'pruebas',
  serie: 'E',
  folio: '000001',
  fecha: '2026-12-04T10:00:00',
  uuid: null,
  emisor: {
    rfc: 'BBB010101BBB',
    nombre: 'EMISOR FICTICIO',
    regimenFiscal: 'R-2',
    lugarExpedicion: '00001',
  },
  receptor: {
    terceroId: 't-1',
    rfc: 'AAA010101AAA',
    nombre: 'CLIENTE FICTICIO',
    regimenFiscal: 'R-1',
    codigoPostal: '00000',
  },
  usoCfdi: 'U-1',
  formaPago: 'P-1',
  metodoPago: 'M-1',
  moneda: 'MXN',
  subtotal: 2084.16,
  descuento: 0,
  impuestos: 333.47,
  total: 2417.63,
  documentos: [
    { documentoId: 'd-1', folio: 'V-001', papel: 'corrige', total: 2417.63, activo: false },
  ],
  relacionados: [],
  rechazo: { codigo: 'X-1', mensaje: 'Clave ficticia no válida.', queHacer: 'Corrija la clave.' },
  acciones: ['reintentar'],
  version: 2,
  creadoEn: '2026-12-04T10:00:00-06:00',
};
const NUEVO = {
  ...EGRESO,
  id: 'e-2',
  folio: '000002',
  estado: 'pendiente',
  rechazo: null,
  acciones: [],
  version: 1,
  reintentoDe: { id: 'e-1', folio: 'E000001', estado: 'rechazado' },
};

@Component({ template: '' })
class Anfitrion {}

async function montar(comprobante: object = EGRESO) {
  const ctl = configurar([], { banderas: { fis: true } });
  await conSesion(ctl, permisos(...TODOS));
  const f = TestBed.createComponent(Anfitrion);
  abrirComprobanteFiscal(TestBed.inject(SuperposicionServicio), 'e-1');
  await asentar(f);
  ctl.expectOne(UNO).flush(comprobante);
  await asentar(f);
  return { ctl, ver: () => asentar(f) };
}

type Montaje = Awaited<ReturnType<typeof montar>>;

const q = (selector: string) => capa().querySelector<HTMLElement>(selector);
const texto = (selector: string) => q(selector)?.textContent?.replace(/\s+/g, ' ') ?? '';

async function pulsar(m: Montaje, selector: string) {
  q(selector)!.click();
  await m.ver();
}

async function capturar(m: Montaje, motivo = 'Clave corregida') {
  await pulsar(m, '[data-abrir-reintentar]');
  escribir(campoPorEtiqueta(capa(), 'Qué se corrigió'), motivo);
  await m.ver();
}

describe('Reintentar una nota de crédito (IT-161; SPEC-FIS-001, enmienda de DEC-195)', () => {
  afterEach(limpiar);

  it('DEC-195 caso 14: sin la acción `reintentar` no se ofrece el botón', async () => {
    await montar({ ...EGRESO, acciones: [] });
    expect(q('[data-total-comprobante]')).not.toBeNull();
    expect(q('[data-abrir-reintentar]')).toBeNull();
  });

  it('BR-FIS-003: dice qué pasó y qué hacer, pide el motivo y emite la nota nueva; sin faltas de axe', async () => {
    const m = await montar();
    await pulsar(m, '[data-abrir-reintentar]');
    expect(texto('[data-que-paso]')).toContain('Clave ficticia no válida.');
    expect(texto('[data-que-paso]')).toContain('Corrija la clave.');
    expect(await violacionesAxe(capa())).toEqual([]);
    await pulsar(m, '[data-confirmar]');
    m.ctl.expectNone(REINTENTAR);
    escribir(campoPorEtiqueta(capa(), 'Qué se corrigió'), '  Clave corregida  ');
    await m.ver();
    await pulsar(m, '[data-confirmar]');
    const p = m.ctl.expectOne(REINTENTAR);
    expect(p.request.method).toBe('POST');
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(p.request.body).toEqual({
      comprobanteId: expect.stringMatching(/^[0-9a-f-]{36}$/),
      motivo: 'Clave corregida',
      version: 2,
    });
    p.flush(NUEVO);
    await m.ver();
    m.ctl.match(`${F}/comprobantes/e-2`).forEach((r) => r.flush(NUEVO));
    await m.ver();
    expect(texto('[data-hecho]')).toContain('E000002 registrada');
    expect(texto('[data-ver-anterior]')).toContain('E000001');
    expect(q('[data-abrir-reintentar]')).toBeNull();
  });

  it('DEC-195 caso 08: en espera muestra el motivo en palabras y no deja confirmar', async () => {
    const m = await montar();
    await capturar(m);
    await pulsar(m, '[data-confirmar]');
    m.ctl
      .expectOne(REINTENTAR)
      .flush(
        { codigo: 'fis.nota_credito.en_espera', mensaje: 'interno', motivo: 'sustitucionEnCurso' },
        { status: 422, statusText: 'x' },
      );
    await m.ver();
    expect(texto('[data-en-espera]')).toContain('sustitución en curso');
    expect(texto('[data-en-espera]')).toContain('Esperar su resultado');
    expect((q('[data-confirmar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('409 ya reintentada: lo explica y vuelve a leer, sin reenviar', async () => {
    const m = await montar();
    await capturar(m);
    await pulsar(m, '[data-confirmar]');
    m.ctl
      .expectOne(REINTENTAR)
      .flush({ codigo: 'fis.nota_credito.ya_reintentada' }, { status: 409, statusText: 'x' });
    await m.ver();
    m.ctl.expectNone(REINTENTAR);
    expect(texto('[data-error-reintento]')).toContain('ya se volvió a emitir');
    m.ctl.expectOne(UNO).flush({ ...EGRESO, acciones: [] });
  });

  it('con la respuesta perdida queda congelado: mismo cuerpo y misma clave', async () => {
    const m = await montar();
    await capturar(m);
    await pulsar(m, '[data-confirmar]');
    const primera = m.ctl.expectOne(REINTENTAR);
    primera.error(new ProgressEvent('error'));
    await m.ver();
    expect(q('[data-sin-respuesta]')).not.toBeNull();
    expect(q('[data-confirmar]')).toBeNull();
    await pulsar(m, '[data-repetir]');
    const segunda = m.ctl.expectOne(REINTENTAR);
    expect(segunda.request.body).toEqual(primera.request.body);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(
      primera.request.headers.get('Idempotency-Key'),
    );
    segunda.flush({ yaExistia: true, comprobante: NUEVO });
    await m.ver();
    m.ctl.match(`${F}/comprobantes/e-2`).forEach((r) => r.flush(NUEVO));
    await m.ver();
    expect(texto('[data-hecho]')).toContain('E000002');
  });

  it('DEC-195 caso 14: la lista filtra «Notas por rehacer» con reintentable=true', async () => {
    const ctl = configurar([], { banderas: { fis: true } });
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(Facturas);
    const vacia = { datos: [], pagina: 1, tamano: 20, total: 0 };
    const contestar = async () => {
      await asentar(f);
      const pendientes = ctl.match((r) => r.url === `${F}/comprobantes`);
      pendientes.forEach((r) => r.flush(vacia));
      await asentar(f);
      return pendientes.map((r) => r.request.params.get('reintentable'));
    };
    expect(await contestar()).not.toContain('true');
    (f.nativeElement as HTMLElement).querySelector<HTMLInputElement>('[data-por-rehacer]')!.click();
    expect(await contestar()).toContain('true');
  });
});
