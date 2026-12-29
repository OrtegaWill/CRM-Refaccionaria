import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import {
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  FORMA_EFECTIVO,
  FORMA_TARJETA,
  FORMAS_URL,
  PERMISOS_DE_CAJA,
  POS,
} from '../../pruebas/ven';
import { ArqueoDialogo, CorteDialogo } from './turno-dialogos';

/** IT-296, D1 (SPEC-POS-001, FR-POS-007): el arqueo se puede repetir aunque se haya perdido una respuesta. */
const ARQUEO = `${POS}/turnos/t-1/arqueo`;
const esperar = () => new Promise((r) => setTimeout(r, 20));

describe('IT-296 D1: arqueo corregido tras una respuesta perdida', () => {
  afterEach(() => limpiar());

  it('FR-POS-007: dice que el anterior quedó y el cambio no, conserva la captura y el segundo envío registra', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...PERMISOS_DE_CAJA));
    TestBed.inject(SuperposicionServicio).abrirDialogo(ArqueoDialogo, {
      titulo: 'Arqueo',
      datos: { turnoId: 't-1' },
    });
    await esperar();
    ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([FORMA_EFECTIVO], 200));
    await esperar();
    const contado = () => campoPorEtiqueta(capa(), 'Contado en Efectivo')!;
    const registrar = async () => {
      (capa().querySelector('[data-guardar-arqueo]') as HTMLButtonElement).click();
      await esperar();
      return ctl.expectOne(ARQUEO);
    };

    escribir(contado(), '10');
    await esperar();
    const perdido = await registrar();
    const idOriginal = perdido.request.body.arqueoId;
    perdido.error(new ProgressEvent('error'), { status: 0 });
    await esperar();

    escribir(contado(), '12.5');
    await esperar();
    const corregido = await registrar();
    expect(corregido.request.body.arqueoId).toBe(idOriginal);
    corregido.flush(
      {
        codigo: 'pos.arqueo.ya_registrado',
        mensaje: 'Ese arqueo ya se registró.',
        arqueoId: idOriginal,
      },
      { status: 409, statusText: 'Conflict' },
    );
    await esperar();
    const aviso = capa().querySelector('[data-error-arqueo]')?.textContent ?? '';
    expect(aviso).toContain('El arqueo anterior sí quedó guardado');
    expect(aviso).toContain('el cambio no');
    expect(capa().querySelector('[data-arqueo-registrado]')).toBeNull();
    expect(contado().value).toBe('12.5');

    const nuevo = await registrar();
    expect(nuevo.request.body.arqueoId).not.toBe(idOriginal);
    expect(nuevo.request.body.declarado).toEqual(corregido.request.body.declarado);
    expect(nuevo.request.headers.get('Idempotency-Key')).not.toBe(
      corregido.request.headers.get('Idempotency-Key'),
    );
    nuevo.flush({
      id: nuevo.request.body.arqueoId,
      tipo: 'arqueo',
      creadoEn: '2026-12-05T10:00:00-06:00',
      declarado: nuevo.request.body.declarado,
    });
    await esperar();
    expect(capa().querySelector('[data-arqueo-registrado]')).not.toBeNull();
    expect(capa().querySelector('[data-error-arqueo]')).toBeNull();
  });
});

/** IT-348, U1 (BR-POS-003, FR-POS-007; diseno-interfaz §5): Enter no cierra el turno ni registra el arqueo. */
describe('IT-348 U1: Enter pasa de campo y cerrar turno con formas vacías se confirma', () => {
  afterEach(() => limpiar());

  const CORTE = `${POS}/turnos/t-1/corte`;
  async function abrir(cual: 'corte' | 'arqueo') {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...PERMISOS_DE_CAJA));
    const sup = TestBed.inject(SuperposicionServicio);
    if (cual === 'corte')
      sup.abrirDialogo(CorteDialogo, {
        titulo: 'Corte',
        datos: { turno: { id: 't-1', version: 1, cajero: { id: 'u-1', nombre: 'Cajera' } } },
      });
    else sup.abrirDialogo(ArqueoDialogo, { titulo: 'Arqueo', datos: { turnoId: 't-1' } });
    await esperar();
    ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([FORMA_EFECTIVO, FORMA_TARJETA], 200));
    await esperar();
    return ctl;
  }
  const campo = (etiqueta: string) => campoPorEtiqueta(capa(), etiqueta) as HTMLInputElement;
  const enter = async (c: HTMLInputElement, shiftKey = false) => {
    const e = new KeyboardEvent('keydown', {
      key: 'Enter',
      shiftKey,
      bubbles: true,
      cancelable: true,
    });
    c.focus();
    c.dispatchEvent(e);
    await esperar();
    return e;
  };
  const pulsarCerrar = async () => {
    (capa().querySelector('[data-cerrar-turno]') as HTMLButtonElement).click();
    await esperar();
  };

  for (const [cual, url] of [
    ['corte', CORTE],
    ['arqueo', ARQUEO],
  ] as const) {
    it(`FR-POS-007: en el ${cual}, Enter no envía y pasa al campo siguiente`, async () => {
      const ctl = await abrir(cual);
      const primero = campo('Contado en Efectivo');
      escribir(primero, '10');
      await esperar();
      const e = await enter(primero);
      expect(e.defaultPrevented).toBe(true);
      expect(document.activeElement).toBe(campo('Contado en Tarjeta'));
      expect((await enter(campo('Contado en Tarjeta'), true)).defaultPrevented).toBe(true);
      ctl.expectNone(url);
    });
  }

  it('BR-POS-003: con una forma vacía se nombra y no sale la petición hasta aceptar', async () => {
    const ctl = await abrir('corte');
    escribir(campo('Contado en Efectivo'), '10');
    await esperar();
    expect((await enter(campo('Observaciones (opcional)'))).defaultPrevented).toBe(true);
    await pulsarCerrar();
    ctl.expectNone(CORTE);
    const aviso = document.querySelector('app-confirmacion [data-mensaje]')?.textContent ?? '';
    expect(aviso).toContain('Tarjeta');
    expect(aviso).not.toContain('Efectivo');
    (document.querySelector('app-confirmacion button[type="button"]') as HTMLButtonElement).click();
    await esperar();
    ctl.expectNone(CORTE);
    await pulsarCerrar();
    (document.querySelector('app-confirmacion button[type="submit"]') as HTMLButtonElement).click();
    await esperar();
    expect(ctl.expectOne(CORTE).request.body.declarado).toEqual([
      { formaPagoId: 'EFE', importe: 10 },
      { formaPagoId: 'TAR', importe: 0 },
    ]);
  });

  it('BR-POS-003: pulsar dos veces «Cerrar turno» abre una sola confirmación y envía una sola vez', async () => {
    const ctl = await abrir('corte');
    escribir(campo('Contado en Efectivo'), '10');
    await esperar();
    const cerrar = capa().querySelector('[data-cerrar-turno]') as HTMLButtonElement;
    cerrar.click();
    cerrar.click();
    await esperar();
    expect(document.querySelectorAll('app-confirmacion')).toHaveLength(1);
    (document.querySelector('app-confirmacion button[type="submit"]') as HTMLButtonElement).click();
    await esperar();
    expect(ctl.match(CORTE)).toHaveLength(1);
  });

  it('BR-POS-003: con todas las formas escritas el botón envía sin preguntar', async () => {
    const ctl = await abrir('corte');
    escribir(campo('Contado en Efectivo'), '10');
    escribir(campo('Contado en Tarjeta'), '0');
    await esperar();
    await pulsarCerrar();
    expect(document.querySelector('app-confirmacion')).toBeNull();
    ctl.expectOne(CORTE);
  });

  it('BR-POS-003 (IT-958): Enter doble con todo contado envía una sola petición', async () => {
    const ctl = await abrir('corte');
    escribir(campo('Contado en Efectivo'), '10');
    escribir(campo('Contado en Tarjeta'), '5');
    await esperar();
    const form = capa().querySelector('form') as HTMLFormElement;
    form.requestSubmit();
    form.requestSubmit();
    await esperar();
    expect(ctl.match(CORTE)).toHaveLength(1);
  });

  it('BR-POS-003 (IT-958): cancelar la confirmación de vacías no envía y deja el botón habilitado', async () => {
    const ctl = await abrir('corte');
    escribir(campo('Contado en Efectivo'), '10');
    await esperar();
    await pulsarCerrar();
    (document.querySelector('app-confirmacion button[type="button"]') as HTMLButtonElement).click();
    await esperar();
    ctl.expectNone(CORTE);
    expect((capa().querySelector('[data-cerrar-turno]') as HTMLButtonElement).disabled).toBe(false);
  });

  it('BR-POS-003 (IT-958): Escape en la confirmación no deja «guardando» y se puede volver a cerrar', async () => {
    const ctl = await abrir('corte');
    escribir(campo('Contado en Efectivo'), '10');
    await esperar();
    await pulsarCerrar();
    document
      .querySelector('app-confirmacion')
      ?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await esperar();
    ctl.expectNone(CORTE);
    expect((capa().querySelector('[data-cerrar-turno]') as HTMLButtonElement).disabled).toBe(false);
  });
});
