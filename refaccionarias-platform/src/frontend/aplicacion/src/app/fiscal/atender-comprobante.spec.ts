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

// Datos inventados: ninguna clave es del SAT ni de un negocio real.
const F = `${API}/fis`;
const UNO = `${F}/comprobantes/f-1`;
const DESCARTAR = `${UNO}/descartar`;
const VERIFICAR = `${UNO}/verificar`;
const RESOLVER = `${UNO}/resolver`;
const TODOS = ['fis.comprobante.consultar', 'fis.factura.emitir', 'fis.factura.cancelar'];
const UUID = '00000000-0000-0000-0000-0000000000aa';

const COMPROBANTE = {
  id: 'f-1',
  tipo: 'ingreso',
  estado: 'pendiente',
  requiereAtencion: false,
  ambiente: 'pruebas',
  serie: 'F',
  folio: '000001',
  fecha: '2026-12-03T10:00:00',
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
    { documentoId: 'd-1', folio: 'V-001', papel: 'ampara', total: 2417.63, activo: true },
  ],
  relacionados: [],
  acciones: [],
  version: 1,
  creadoEn: '2026-12-03T10:00:00-06:00',
};
const EN_COLA = { ...COMPROBANTE, acciones: ['descartar'] };
const INCIERTO = {
  ...COMPROBANTE,
  estado: 'porConfirmar',
  requiereAtencion: true,
  atencionMotivo: 'Motivo de atención ficticio',
  acciones: ['verificar'],
  version: 4,
};
const DESCARTADO = { ...COMPROBANTE, estado: 'descartado', version: 2 };
const TIMBRADO = { ...COMPROBANTE, estado: 'timbrado', uuid: UUID, version: 5 };

@Component({ template: '' })
class Anfitrion {}

async function montar(comprobante: object = INCIERTO, p = TODOS) {
  const ctl = configurar([], { banderas: { fis: true } });
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Anfitrion);
  abrirComprobanteFiscal(TestBed.inject(SuperposicionServicio), 'f-1');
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

async function llenar(m: Montaje, etiqueta: string, valor: string) {
  escribir(campoPorEtiqueta(capa(), etiqueta), valor);
  await m.ver();
}

describe('Descartar, verificar y resolver un comprobante (IT-139; SPEC-FIS-001 §6.1 puntos 6 y 8)', () => {
  afterEach(limpiar);

  it('sin acciones del servidor no ofrece ninguna, aunque pida atención', async () => {
    await montar({ ...INCIERTO, acciones: [] });
    expect(q('[data-total-comprobante]')).not.toBeNull();
    expect(q('[data-abrir]')).toBeNull();
  });

  it('resolver solo se ofrece si además pide atención', async () => {
    await montar({ ...INCIERTO, requiereAtencion: false });
    expect(q('[data-abrir="verificar"]')).not.toBeNull();
    expect(q('[data-abrir="resolver"]')).toBeNull();
    expect(q('[data-abrir="descartar"]')).toBeNull();
  });

  it('descartar exige motivo, confirma con el cuerpo exacto y clave; sin faltas de axe', async () => {
    const m = await montar(EN_COLA);
    await pulsar(m, '[data-abrir="descartar"]');
    m.ctl.expectNone(DESCARTAR);
    await pulsar(m, '[data-confirmar]');
    m.ctl.expectNone(DESCARTAR);
    expect(capa().textContent).toContain('Es obligatorio');
    await llenar(m, 'Por qué se descarta', ' Motivo ficticio ');
    expect(await violacionesAxe(capa())).toEqual([]);
    await pulsar(m, '[data-confirmar]');
    const p = m.ctl.expectOne(DESCARTAR);
    expect(p.request.method).toBe('POST');
    expect(p.request.body).toEqual({ motivo: 'Motivo ficticio', version: 1 });
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    p.flush(DESCARTADO);
    await m.ver();
    expect(texto('[data-hecho]')).toContain('se descartó');
    expect(q('[data-abrir]')).toBeNull();
  });

  it('descartar lo ya enviado (409) muestra el mensaje del servidor y vuelve a leer sin reenviar', async () => {
    const m = await montar(EN_COLA);
    await pulsar(m, '[data-abrir="descartar"]');
    await llenar(m, 'Por qué se descarta', 'Motivo ficticio');
    await pulsar(m, '[data-confirmar]');
    m.ctl
      .expectOne(DESCARTAR)
      .flush(
        { codigo: 'fis.comprobante.ya_enviado', mensaje: 'Ya se envió (ficticio).' },
        { status: 409, statusText: 'x' },
      );
    await m.ver();
    m.ctl.expectNone(DESCARTAR);
    m.ctl.expectOne(UNO).flush(INCIERTO);
    await m.ver();
    expect(texto('[data-error-atencion]')).toContain('Ya se envió (ficticio).');
  });

  it('verificar pide confirmación y manda solo la versión; sin faltas de axe', async () => {
    const m = await montar();
    await pulsar(m, '[data-abrir="verificar"]');
    m.ctl.expectNone(VERIFICAR);
    expect(document.activeElement).toBe(q('[data-confirmar]'));
    expect(await violacionesAxe(capa())).toEqual([]);
    await pulsar(m, '[data-confirmar]');
    const p = m.ctl.expectOne(VERIFICAR);
    expect(p.request.body).toEqual({ version: 4 });
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    p.flush(TIMBRADO);
    await m.ver();
    expect(texto('[data-hecho]')).toContain('quedó: Timbrada');
  });

  it('versión obsoleta: no reenvía, vuelve a leer y el nuevo envío lleva la versión nueva', async () => {
    const m = await montar();
    await pulsar(m, '[data-abrir="verificar"]');
    await pulsar(m, '[data-confirmar]');
    const primera = m.ctl.expectOne(VERIFICAR);
    primera.flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.ver();
    m.ctl.expectNone(VERIFICAR);
    m.ctl.expectOne(UNO).flush({ ...INCIERTO, version: 9 });
    await m.ver();
    expect(texto('[data-error-atencion]')).toContain('Se volvió a leer');
    await pulsar(m, '[data-confirmar]');
    const segunda = m.ctl.expectOne(VERIFICAR);
    expect(segunda.request.body).toEqual({ version: 9 });
    expect(segunda.request.headers.get('Idempotency-Key')).not.toBe(
      primera.request.headers.get('Idempotency-Key'),
    );
  });

  it('con la respuesta perdida queda congelado: mismo cuerpo y misma clave', async () => {
    const m = await montar(EN_COLA);
    await pulsar(m, '[data-abrir="descartar"]');
    await llenar(m, 'Por qué se descarta', 'Motivo ficticio');
    await pulsar(m, '[data-confirmar]');
    const primera = m.ctl.expectOne(DESCARTAR);
    primera.error(new ProgressEvent('error'));
    await m.ver();
    expect(q('[data-sin-respuesta]')).not.toBeNull();
    expect(q('[data-confirmar]')).toBeNull();
    expect(q('[data-volver]')).toBeNull();
    await pulsar(m, '[data-repetir]');
    const segunda = m.ctl.expectOne(DESCARTAR);
    expect(segunda.request.body).toEqual(primera.request.body);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(
      primera.request.headers.get('Idempotency-Key'),
    );
    segunda.flush(DESCARTADO);
    await m.ver();
    expect(texto('[data-hecho]')).toContain('se descartó');
  });

  it('resolver como timbrado exige resultado, folio fiscal y observaciones; cuerpo exacto', async () => {
    const m = await montar();
    await pulsar(m, '[data-abrir="resolver"]');
    await pulsar(m, '[data-confirmar]');
    m.ctl.expectNone(RESOLVER);
    expect(q('[data-error-resultado]')).not.toBeNull();
    await pulsar(m, 'input[value="timbrado"]');
    await llenar(m, 'Folio fiscal', 'corto');
    await llenar(m, 'Qué se comprobó y dónde', 'Revisión ficticia');
    await pulsar(m, '[data-confirmar]');
    m.ctl.expectNone(RESOLVER);
    expect(capa().textContent).toContain('36 caracteres');
    await llenar(m, 'Folio fiscal', UUID);
    expect(await violacionesAxe(capa())).toEqual([]);
    await pulsar(m, '[data-confirmar]');
    const p = m.ctl.expectOne(RESOLVER);
    expect(p.request.body).toEqual({
      resultado: 'timbrado',
      uuid: UUID,
      observaciones: 'Revisión ficticia',
      version: 4,
    });
    p.flush(TIMBRADO);
    await m.ver();
    expect(texto('[data-hecho]')).toContain('quedó: Timbrada');
  });

  it('resolver como no timbrado no manda folio fiscal', async () => {
    const m = await montar();
    await pulsar(m, '[data-abrir="resolver"]');
    await pulsar(m, 'input[value="noTimbrado"]');
    await llenar(m, 'Qué se comprobó y dónde', 'Revisión ficticia');
    await pulsar(m, '[data-confirmar]');
    const p = m.ctl.expectOne(RESOLVER);
    expect(p.request.body).toEqual({
      resultado: 'noTimbrado',
      observaciones: 'Revisión ficticia',
      version: 4,
    });
    p.flush({ ...COMPROBANTE, version: 5 });
    await m.ver();
    expect(texto('[data-hecho]')).toContain('quedó: En cola');
  });

  it('teclado: el foco entra a la acción y regresa al botón al volver', async () => {
    const m = await montar();
    await pulsar(m, '[data-abrir="resolver"]');
    expect(document.activeElement).toBe(q('input[value="timbrado"]'));
    await pulsar(m, '[data-volver]');
    expect(document.activeElement).toBe(q('[data-abrir="resolver"]'));
  });
});
