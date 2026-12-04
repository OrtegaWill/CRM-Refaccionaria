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
import { PRESENTADOR_REAL, atender428, solicitud428 } from '../../pruebas/inv';
import { permisos } from '../../pruebas/ter-cat';
import { abrirComprobanteFiscal } from './comprobante-panel';

// Datos inventados: ninguna clave es del SAT ni de un negocio real.
const F = `${API}/fis`;
const UNO = `${F}/comprobantes/f-1`;
const CANCELAR = `${UNO}/cancelar`;
const SUSTITUIR = `${UNO}/sustituir`;
const TODOS = ['fis.comprobante.consultar', 'fis.factura.cancelar'];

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
const TIMBRADO = {
  ...COMPROBANTE,
  estado: 'timbrado',
  uuid: '00000000-0000-0000-0000-0000000000aa',
  version: 3,
};
const EN_PROCESO = {
  ...TIMBRADO,
  estado: 'cancelacionEnProceso',
  version: 4,
  cancelacion: {
    motivo: '02',
    estado: 'cancelacionEnProceso',
    solicitadaEn: '2026-12-04T10:00:00-06:00',
  },
};

@Component({ template: '' })
class Anfitrion {}

async function montar(comprobante: object = TIMBRADO, p = TODOS, con428 = false) {
  const ctl = configurar(
    [],
    { banderas: { fis: true, core002: con428 } },
    con428 ? [PRESENTADOR_REAL] : [],
  );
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

async function capturarCancelacion(m: Montaje, motivo = '02') {
  await pulsar(m, '[data-abrir-cancelar]');
  await pulsar(m, `input[value="${motivo}"]`);
  escribir(campoPorEtiqueta(capa(), 'Por qué se cancela'), 'Motivo ficticio');
  await m.ver();
}

describe('Cancelar y sustituir un comprobante (IT-121; SPEC-FIS-001 §6.1 punto 13)', () => {
  afterEach(limpiar);

  it('sin `fis.factura.cancelar` no ofrece cancelar ni sustituir', async () => {
    await montar(TIMBRADO, ['fis.comprobante.consultar', 'fis.factura.emitir']);
    expect(q('[data-total-comprobante]')).not.toBeNull();
    expect(q('[data-abrir-cancelar]')).toBeNull();
    expect(q('[data-abrir-sustituir]')).toBeNull();
  });

  it('solo un comprobante timbrado se cancela; el pendiente no', async () => {
    await montar(COMPROBANTE);
    expect(q('[data-abrir-cancelar]')).toBeNull();
    expect(q('[data-abrir-sustituir]')).toBeNull();
  });

  it('una global solo se cancela con 02: sin 03 y sin sustituir', async () => {
    const m = await montar({ ...TIMBRADO, tipo: 'global' });
    expect(q('[data-abrir-sustituir]')).toBeNull();
    await pulsar(m, '[data-abrir-cancelar]');
    expect(
      Array.from(capa().querySelectorAll<HTMLInputElement>('[data-motivos] input')).map(
        (i) => i.value,
      ),
    ).toEqual(['02']);
  });

  it('cancela con motivo 03, versión y clave; muestra la cancelación en proceso; sin faltas de axe', async () => {
    const m = await montar();
    await capturarCancelacion(m, '03');
    expect(await violacionesAxe(capa())).toEqual([]);
    await pulsar(m, '[data-confirmar]');
    const p = m.ctl.expectOne(CANCELAR);
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(p.request.body).toEqual({
      cancelacionId: expect.any(String),
      motivo: '03',
      observaciones: 'Motivo ficticio',
      version: 3,
    });
    p.flush(EN_PROCESO);
    await m.ver();
    expect(texto('[data-cancelacion]')).toContain('Cancelación en proceso');
    expect(texto('[data-cancelacion]')).toContain('Sigue vigente ante el SAT');
    expect(q('[data-abrir-cancelar]')).toBeNull();
  });

  it('muestra por qué no procedió una cancelación', async () => {
    await montar({
      ...TIMBRADO,
      cancelacion: {
        ...EN_PROCESO.cancelacion,
        estado: 'timbrado',
        rechazo: 'El receptor la rechazó.',
      },
    });
    expect(texto('[data-cancelacion]')).toContain('La cancelación no procedió');
    expect(texto('[data-rechazo-cancelacion]')).toContain('El receptor la rechazó.');
  });

  it('el sustituto con la 01 del original en proceso: muestra el mensaje del servidor', async () => {
    const m = await montar();
    await capturarCancelacion(m);
    await pulsar(m, '[data-confirmar]');
    m.ctl.expectOne(CANCELAR).flush(
      {
        codigo: 'fis.comprobante.sustitucion_en_curso',
        mensaje: 'La cancelación 01 del original sigue en proceso.',
      },
      { status: 422, statusText: 'x' },
    );
    await m.ver();
    expect(texto('[data-error-cambio]')).toContain(
      'La cancelación 01 del original sigue en proceso.',
    );
  });

  it('con notas de crédito vivas las enumera', async () => {
    const m = await montar();
    await capturarCancelacion(m);
    await pulsar(m, '[data-confirmar]');
    m.ctl.expectOne(CANCELAR).flush(
      {
        codigo: 'fis.comprobante.con_relacionados',
        mensaje: 'Hay notas de crédito vivas.',
        relacionados: [{ id: 'e-1', serie: 'E', folio: '000009', estado: 'timbrado' }],
      },
      { status: 422, statusText: 'x' },
    );
    await m.ver();
    expect(texto('[data-relacionados-vivos]')).toContain('E000009');
  });

  it('409 de versión obsoleta: no reenvía, vuelve a leer y el nuevo envío lleva la versión nueva', async () => {
    const m = await montar();
    await capturarCancelacion(m);
    await pulsar(m, '[data-confirmar]');
    const primera = m.ctl.expectOne(CANCELAR);
    primera.flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.ver();
    m.ctl.expectNone(CANCELAR);
    m.ctl.expectOne(UNO).flush({ ...TIMBRADO, version: 8 });
    await m.ver();
    expect(texto('[data-error-cambio]')).toContain('Se volvió a leer');
    await pulsar(m, '[data-confirmar]');
    const segunda = m.ctl.expectOne(CANCELAR);
    expect(segunda.request.body.version).toBe(8);
    expect(segunda.request.headers.get('Idempotency-Key')).not.toBe(
      primera.request.headers.get('Idempotency-Key'),
    );
  });

  it('con la respuesta perdida queda congelado: mismo cuerpo y misma clave', async () => {
    const m = await montar();
    await capturarCancelacion(m);
    await pulsar(m, '[data-confirmar]');
    const primera = m.ctl.expectOne(CANCELAR);
    primera.error(new ProgressEvent('error'));
    await m.ver();
    expect(q('[data-sin-respuesta]')).not.toBeNull();
    expect(q('[data-confirmar]')).toBeNull();
    expect(q('[data-volver]')).toBeNull();
    await pulsar(m, '[data-repetir]');
    const segunda = m.ctl.expectOne(CANCELAR);
    expect(segunda.request.body).toEqual(primera.request.body);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(
      primera.request.headers.get('Idempotency-Key'),
    );
    segunda.flush(EN_PROCESO);
    await m.ver();
    expect(texto('[data-hecho]')).toContain('quedó pedida');
  });

  it('sobre el límite del rol (428) autoriza otra persona y reenvía con la misma clave', async () => {
    const m = await montar(TIMBRADO, TODOS, true);
    await capturarCancelacion(m);
    q('[data-confirmar]')!.click();
    const { clave, reenvio } = await atender428(
      m.ctl,
      CANCELAR,
      solicitud428('fis.factura.cancelar', 2417.63, 'importe'),
    );
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(reenvio.request.body).toMatchObject({
      motivo: '02',
      version: 3,
      autorizacionId: 'sol-1',
    });
    reenvio.flush(EN_PROCESO);
    await m.ver();
    expect(texto('[data-cancelacion]')).toContain('Cancelación en proceso');
  });

  it('sustituye con el cuerpo exacto y deja ver el sustituto; el original no cambia todavía', async () => {
    const m = await montar();
    await pulsar(m, '[data-abrir-sustituir]');
    escribir(campoPorEtiqueta(capa(), 'Qué se corrige'), 'Corrección ficticia');
    await m.ver();
    await pulsar(m, '[data-confirmar]');
    const p = m.ctl.expectOne(SUSTITUIR);
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(p.request.body).toEqual({
      comprobanteId: expect.any(String),
      usoCfdi: 'U-1',
      observaciones: 'Corrección ficticia',
      version: 3,
    });
    p.flush({ ...COMPROBANTE, id: 'f-2', folio: '000002' }, { status: 201, statusText: 'x' });
    await m.ver();
    m.ctl.expectOne(UNO).flush({ ...TIMBRADO, version: 4 });
    await m.ver();
    expect(texto('[data-hecho]')).toContain('F000002');
    expect(texto('[data-hecho]')).toContain('sigue vigente');
    await pulsar(m, '[data-ver-sustituto]');
    m.ctl.expectOne(`${F}/comprobantes/f-2`).flush({ ...COMPROBANTE, id: 'f-2', folio: '000002' });
    await m.ver();
    expect(texto('[data-folio]')).toContain('F000002');
  });

  async function capturarSustitucion(m: Montaje) {
    await pulsar(m, '[data-abrir-sustituir]');
    escribir(campoPorEtiqueta(capa(), 'Qué se corrige'), 'Corrección ficticia');
    await m.ver();
    await pulsar(m, '[data-confirmar]');
    return m.ctl.expectOne(SUSTITUIR);
  }

  it('sustituir con la respuesta perdida: congelado, mismo cuerpo y misma clave', async () => {
    const m = await montar();
    const primera = await capturarSustitucion(m);
    primera.error(new ProgressEvent('error'));
    await m.ver();
    expect(q('[data-sin-respuesta]')).not.toBeNull();
    expect(q('[data-confirmar]')).toBeNull();
    expect(q('[data-volver]')).toBeNull();
    await pulsar(m, '[data-repetir]');
    const segunda = m.ctl.expectOne(SUSTITUIR);
    expect(segunda.request.body).toEqual(primera.request.body);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(
      primera.request.headers.get('Idempotency-Key'),
    );
  });

  it('con `fis.forma_pago.requerida` ofrece las opciones y envía la elegida', async () => {
    const m = await montar();
    const primera = await capturarSustitucion(m);
    expect(q('[data-volver]')).toHaveProperty('disabled', true);
    primera.flush(
      { codigo: 'fis.forma_pago.requerida', opciones: ['P-1', 'P-2'] },
      { status: 422, statusText: 'x' },
    );
    await m.ver();
    expect(
      Array.from(capa().querySelectorAll<HTMLInputElement>('[data-formas] input')).map(
        (i) => i.value,
      ),
    ).toEqual(['P-1', 'P-2']);
    await pulsar(m, 'input[value="P-2"]');
    await pulsar(m, '[data-confirmar]');
    const segunda = m.ctl.expectOne(SUSTITUIR);
    expect(segunda.request.body).toEqual({ ...primera.request.body, formaPago: 'P-2' });
  });

  it('con `yaExistia` y el sustituto timbrado avisa que se volvió a pedir la cancelación', async () => {
    const m = await montar();
    const p = await capturarSustitucion(m);
    p.flush({ yaExistia: true, comprobante: { ...TIMBRADO, id: 'f-2', folio: '000002' } });
    await m.ver();
    m.ctl.expectOne(UNO).flush(EN_PROCESO);
    await m.ver();
    expect(texto('[data-hecho]')).toContain('F000002 ya estaba timbrado');
    expect(texto('[data-hecho]')).toContain('se volvió a pedir la cancelación');
  });
});
