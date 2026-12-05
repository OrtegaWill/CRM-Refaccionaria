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
import { FORMA_EFECTIVO, FORMAS_URL, PERMISOS_DE_CAJA, POS } from '../../pruebas/ven';
import { ArqueoDialogo } from './turno-dialogos';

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
