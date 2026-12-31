import { TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { campoPorEtiqueta, capa, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { VEN, configurarVen } from '../../pruebas/ven';
import { SaldoFavorDialogo } from './saldo-favor-dialogo';

/** IT-328 T3 (diseno-interfaz §4 y §7; regla dura 11): la aplicación de saldo a favor no se pierde sin aviso. */
const DOC = {
  id: 'doc-1',
  folio: 'A-000777',
  estado: 'confirmado',
  moneda: 'MXN',
  saldoPorPagar: 500,
  version: 4,
  lineas: [],
};
const APLICAR = `${VEN}/documentos/doc-1/aplicar-saldo-favor`;
const esperar = (ms = 20) => new Promise((r) => setTimeout(r, ms));

const SALDOS = { datos: [], pagina: 1, tamano: 1, total: 1, saldoTotal: 120 };

async function abrir({ saldoRoto = false } = {}) {
  const ctl = configurarVen();
  await conSesion(ctl, permisos('pos.cobro.registrar', 'fin.abono.registrar'));
  const ref = TestBed.inject(SuperposicionServicio).abrirDialogo(SaldoFavorDialogo, {
    titulo: 'Saldo a favor',
    datos: { documentoId: 'doc-1', folio: 'A-000777', clienteId: 't-1' },
  });
  const cierres: unknown[] = [];
  ref.cerrado.subscribe((r) => cierres.push(r));
  await esperar();
  ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOC);
  const saldos = ctl.expectOne((r) => r.url.endsWith('/fin/saldos-favor'));
  if (saldoRoto) saldos.flush({}, { status: 503, statusText: 'x' });
  else saldos.flush(SALDOS);
  await esperar();
  const campo = () => campoPorEtiqueta(capa(), 'Importe a aplicar')!;
  const cancelar = () =>
    Array.from(capa().querySelectorAll('button')).find(
      (b) => b.textContent?.trim() === 'Cancelar',
    )!;
  /** Enter en un campo es el envío de su formulario (jsdom no lo simula). */
  const enter = async () => {
    const formulario = campo().closest('form');
    expect(formulario?.querySelector('button[type="submit"]')).toBeTruthy();
    formulario!.requestSubmit();
    await esperar();
  };
  return { ctl, cierres, campo, cancelar, enter };
}

describe('IT-328 T3: diálogo de saldo a favor', () => {
  afterEach(() => limpiar());

  it('Enter en «Importe a aplicar» envía una sola vez', async () => {
    const m = await abrir();
    escribir(m.campo(), '80.50');
    await esperar();
    await m.enter();
    await m.enter();
    const pedidos = m.ctl.match(APLICAR);
    expect(pedidos).toHaveLength(1);
    expect(pedidos[0]!.request.body).toEqual({
      aplicacionId: expect.any(String),
      importe: 80.5,
      version: 4,
    });
  });

  it('Enter con un importe mayor que lo disponible no envía', async () => {
    const m = await abrir();
    escribir(m.campo(), '120.01');
    await esperar();
    await m.enter();
    m.ctl.expectNone(APLICAR);
  });

  const confirmacion = () => capa().querySelector('[role="alertdialog"]');
  const enConfirmacion = async (texto: string) => {
    Array.from(confirmacion()!.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === texto)!
      .click();
    await esperar();
  };

  /** Cada camino de quien descarta pregunta antes; si se dice que no, el diálogo sigue. */
  async function cadaCaminoPregunta(m: Awaited<ReturnType<typeof abrir>>) {
    const caminos = [
      () =>
        capa()
          .querySelector('.ui-dialogo')!
          .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true })),
      () => (capa().querySelector('button[aria-label="Cerrar"]') as HTMLButtonElement).click(),
      () => m.cancelar().click(),
    ];
    for (const camino of caminos) {
      camino();
      await esperar();
      expect(confirmacion()?.textContent).toContain(
        'No se sabe si el saldo a favor quedó aplicado',
      );
      expect(confirmacion()?.textContent).toContain('revise');
      await enConfirmacion('Cancelar');
      expect(confirmacion()).toBeNull();
      expect(m.cierres).toEqual([]);
    }
  }

  async function enviado() {
    const m = await abrir();
    escribir(m.campo(), '80');
    await esperar();
    await m.enter();
    return { m, q: m.ctl.expectOne(APLICAR) };
  }

  for (const [caso, fallar] of [
    ['5xx', (q: TestRequest) => q.flush({}, { status: 503, statusText: 'x' })],
    ['sin red', (q: TestRequest) => q.error(new ProgressEvent('error'))],
  ] as const) {
    it(`sin respuesta (${caso}): se cierra solo tras confirmar; mientras siga abierto el reintento usa la misma clave`, async () => {
      const { m, q } = await enviado();
      const clave = q.request.headers.get('Idempotency-Key');
      fallar(q);
      await esperar();
      await cadaCaminoPregunta(m);
      (capa().querySelector('[data-reintentar]') as HTMLButtonElement).click();
      await esperar();
      const otra = m.ctl.expectOne(APLICAR);
      expect(otra.request.headers.get('Idempotency-Key')).toBe(clave);
      expect(otra.request.body).toEqual(q.request.body);
      fallar(otra);
      await esperar();
      expect(m.cierres).toEqual([]);
      m.cancelar().click();
      await esperar();
      await enConfirmacion('Cerrar sin saberlo');
      expect(m.cierres).toEqual([false]);
    });
  }

  it('petición colgada: no se cierra sola ni sin aviso, y se puede salir tras confirmar', async () => {
    const { m } = await enviado();
    await cadaCaminoPregunta(m);
    m.cancelar().click();
    await esperar();
    await enConfirmacion('Cerrar sin saberlo');
    expect(m.cierres).toEqual([false]);
  });

  it('rechazada la aplicación (422): el dinero no se aplicó, así que cerrar pregunta antes de descartar el importe (IT-1055)', async () => {
    const { m, q } = await enviado();
    q.flush({ codigo: 'ven.documento.sin_saldo' }, { status: 422, statusText: 'x' });
    await esperar();
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOC);
    m.ctl.match((r) => r.url.endsWith('/fin/saldos-favor'));
    await esperar();
    m.cancelar().click();
    await esperar();
    expect(confirmacion()?.textContent).toContain('Captura sin guardar');
    expect(confirmacion()?.textContent).not.toContain('No se sabe');
    await enConfirmacion('Salir y descartar');
    expect(m.cierres).toEqual([false]);
  });

  it('rechazo sin relectura (422): Esc con el importe aún escrito pregunta y «Cancelar» lo conserva (IT-1055)', async () => {
    const { m, q } = await enviado();
    q.flush({ codigo: 'ven.aplicacion.importe_no_valido' }, { status: 422, statusText: 'x' });
    await esperar();
    capa()
      .querySelector('.ui-dialogo')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await esperar();
    expect(confirmacion()?.textContent).toContain('Captura sin guardar');
    await enConfirmacion('Cancelar');
    expect(m.cierres).toEqual([]);
    expect(m.campo().value).toBe('80');
  });

  it('ya registrada (422): el dinero sí se aplicó y cerrar no pregunta (IT-1055)', async () => {
    const { m, q } = await enviado();
    q.flush({ codigo: 'ven.aplicacion.ya_registrada' }, { status: 422, statusText: 'x' });
    await esperar();
    m.ctl.match(`${VEN}/documentos/doc-1`).forEach((r) => r.flush(DOC));
    m.ctl.match((r) => r.url.endsWith('/fin/saldos-favor'));
    await esperar();
    m.cancelar().click();
    await esperar();
    expect(confirmacion()).toBeNull();
    expect(m.cierres).toEqual([false]);
  });

  describe('IT-1055: Esc con un importe escrito y aún no enviado pregunta antes de descartarlo', () => {
    const esc = () =>
      capa()
        .querySelector('.ui-dialogo')!
        .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

    it('Esc, la X y «Cancelar» preguntan «Captura sin guardar» y «Cancelar» de la pregunta conserva el importe', async () => {
      const m = await abrir();
      escribir(m.campo(), '80');
      await esperar();
      const caminos = [
        esc,
        () => (capa().querySelector('button[aria-label="Cerrar"]') as HTMLButtonElement).click(),
        () => m.cancelar().click(),
      ];
      for (const camino of caminos) {
        camino();
        await esperar();
        expect(confirmacion()?.textContent).toContain('Captura sin guardar');
        expect(confirmacion()?.textContent).not.toContain('No se sabe');
        await enConfirmacion('Cancelar');
        expect(confirmacion()).toBeNull();
        expect(m.cierres).toEqual([]);
        expect(m.campo().value).toBe('80');
      }
      m.ctl.expectNone(APLICAR);
    });

    it('confirmar «Salir y descartar» cierra sin aplicar nada', async () => {
      const m = await abrir();
      escribir(m.campo(), '80');
      await esperar();
      m.cancelar().click();
      await esperar();
      await enConfirmacion('Salir y descartar');
      expect(confirmacion()).toBeNull();
      expect(m.cierres).toEqual([false]);
      m.ctl.expectNone(APLICAR);
    });

    it('sin importe escrito, Esc cierra sin preguntar', async () => {
      const m = await abrir();
      escribir(m.campo(), '   ');
      await esperar();
      esc();
      await esperar();
      expect(confirmacion()).toBeNull();
      expect(m.cierres).toHaveLength(1);
      m.ctl.expectNone(APLICAR);
    });

    it('con la respuesta perdida sale solo la pregunta de la aplicación sin saber, nunca las dos', async () => {
      const { m, q } = await enviado();
      q.flush({}, { status: 503, statusText: 'x' });
      await esperar();
      esc();
      await esperar();
      expect(confirmacion()?.textContent).toContain(
        'No se sabe si el saldo a favor quedó aplicado',
      );
      expect(confirmacion()?.textContent).not.toContain('Captura sin guardar');
      await enConfirmacion('Cerrar sin saberlo');
      expect(confirmacion()).toBeNull();
      expect(m.cierres).toHaveLength(1);
    });

    it('ya aplicado, Esc cierra sin preguntar aunque el importe siga escrito', async () => {
      const { m, q } = await enviado();
      q.flush({
        documentoId: 'doc-1',
        folio: 'A-000777',
        aplicado: 80,
        saldoPorPagar: 420,
        saldoFavorRestante: 40,
        pagado: false,
        version: 5,
      });
      await esperar();
      expect(capa().querySelector('[data-aplicado]')).not.toBeNull();
      esc();
      await esperar();
      expect(confirmacion()).toBeNull();
      expect(m.cierres).toHaveLength(1);
    });
  });

  it('al abrir, si el saldo a favor no se pudo leer no se aplica a ciegas: se vuelve a leer', async () => {
    const m = await abrir({ saldoRoto: true });
    escribir(m.campo(), '80');
    await esperar();
    expect((capa().querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
    await m.enter();
    m.ctl.expectNone(APLICAR);
    (capa().querySelector('[data-releer]') as HTMLButtonElement).click();
    await esperar();
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOC);
    m.ctl.expectOne((r) => r.url.endsWith('/fin/saldos-favor')).flush(SALDOS);
    await esperar();
    await m.enter();
    m.ctl.expectOne(APLICAR);
  });
});
