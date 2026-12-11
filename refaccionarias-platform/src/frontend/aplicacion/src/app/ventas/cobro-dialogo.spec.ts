import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { campoPorEtiqueta, capa, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { POS, VEN, configurarVen, responderFormas } from '../../pruebas/ven';
import { ControladorDeCobro } from './cobro';
import { CobroDialogo, DatosDelDialogoDeCobro } from './cobro-dialogo';
import { PosServicio } from '@nucleo/pos';
import { VentasServicio } from '@nucleo/ventas';
import type { PagoPeticion } from '@nucleo/pos';
import { SesionServicio } from '@nucleo';

async function abrir(total = 314.24, parcial = false) {
  const ctl = configurarVen();
  await conSesion(ctl, permisos('pos.cobro.registrar'));
  const enviados: PagoPeticion[][] = [];
  const controlador = new ControladorDeCobro(
    TestBed.inject(PosServicio),
    TestBed.inject(VentasServicio),
    () => TestBed.inject(SesionServicio).usuario(),
  );
  const datos: DatosDelDialogoDeCobro = {
    controlador,
    total,
    moneda: 'MXN',
    etiquetaTotal: 'Total',
    parcial,
    enviar: async (p) => void enviados.push([...p]),
    imprimir: () => undefined,
  };
  TestBed.inject(SuperposicionServicio).abrirDialogo(CobroDialogo, { titulo: 'Cobrar', datos });
  await new Promise((r) => setTimeout(r));
  responderFormas(ctl);
  await new Promise((r) => setTimeout(r));
  await new Promise((r) => setTimeout(r));
  return { ctl, enviados, controlador };
}

const ponerImporte = async (etiqueta: string, v: string) => {
  escribir(campoPorEtiqueta(capa(), etiqueta), v);
  await new Promise((r) => setTimeout(r, 20));
};
const cobrar = () => capa().querySelector('[data-cobrar]') as HTMLButtonElement;
const ctx = () => capa().textContent ?? '';

describe('Diálogo de cobro (IT-033; SPEC-POS-001 §5.1, criterio 6)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('efectivo exacto (IT-515, DEC-262 cambio 8): el efectivo ya no se prellena; Enter sin importes cobra el total en efectivo', async () => {
    const m = await abrir();
    const efectivo = campoPorEtiqueta(capa(), 'Efectivo') as HTMLInputElement;
    expect(efectivo.value).toBe('');
    expect(document.activeElement).toBe(efectivo);
    expect(capa().querySelector('[data-cambio]')).toBeNull();
    expect(cobrar().disabled).toBe(false);
    expect(cobrar().textContent).toContain('Cobrar $314.24 en efectivo');
    cobrar().closest('form')?.requestSubmit();
    await new Promise((r) => setTimeout(r, 20));
    expect(m.enviados[0]).toEqual([
      { pagoId: expect.any(String), formaPagoId: 'EFE', importe: 314.24 },
    ]);
    // Lo enviado queda escrito en el efectivo.
    expect((campoPorEtiqueta(capa(), 'Efectivo') as HTMLInputElement).value).toBe('314.24');
  });

  it('el cambio sale solo del efectivo y cuadra al centavo: 500.00 contra 314.24 es 185.76', async () => {
    await abrir();
    await ponerImporte('Efectivo', '500');
    expect(capa().querySelector('[data-cambio]')?.textContent).toContain('185.76');
    expect(capa().querySelector('[data-pagado]')?.textContent).toContain('500.00');
  });

  it('pagos mixtos: efectivo y tarjeta suman al centavo (0.1 + 0.2) y la tarjeta pide su folio de aprobación', async () => {
    const m = await abrir(0.3);
    await ponerImporte('Efectivo', '0.1');
    await ponerImporte('Tarjeta', '0.2');
    expect(ctx()).toContain('Escribe el folio de aprobación');
    expect(cobrar().disabled).toBe(true);
    await ponerImporte('Folio de aprobación (Tarjeta)', 'AUT123');
    expect(capa().querySelector('[data-pagado]')?.textContent).toContain('0.30');
    expect(capa().querySelector('[data-falta]')).toBeNull();
    expect(cobrar().disabled).toBe(false);
    cobrar().closest('form')?.requestSubmit();
    await new Promise((r) => setTimeout(r, 20));
    expect(m.enviados[0].map((p) => [p.formaPagoId, p.importe, p.referencia])).toEqual([
      ['EFE', 0.1, undefined],
      ['TAR', 0.2, 'AUT123'],
    ]);
  });

  it('un pago electrónico mayor que lo que falta no se acepta y nunca genera cambio', async () => {
    const m = await abrir(314.24);
    await ponerImporte('Efectivo', '');
    await ponerImporte('Tarjeta', '400');
    await ponerImporte('Folio de aprobación (Tarjeta)', 'AUT123');
    expect(ctx()).toContain('no puede ser mayor que lo que falta');
    expect(cobrar().disabled).toBe(true);
    cobrar().closest('form')?.requestSubmit();
    await new Promise((r) => setTimeout(r, 20));
    expect(m.enviados).toEqual([]);
    // Con efectivo de por medio, la tarjeta sigue sin poder pasar del total.
    await ponerImporte('Efectivo', '100');
    expect(cobrar().disabled).toBe(true);
  });

  it('con tarjeta por lo justo y efectivo de más, el cambio es solo del efectivo', async () => {
    await abrir(314.24);
    await ponerImporte('Efectivo', '200');
    await ponerImporte('Tarjeta', '314.24');
    await ponerImporte('Folio de aprobación (Tarjeta)', 'AUT1');
    // 200 + 314.24 = 514.24: el exceso de 200 es menor o igual al efectivo recibido, pero la tarjeta cubre todo.
    expect(capa().querySelector('[data-cambio]')?.textContent).toContain('200.00');
  });

  it('IT-515 (sustituye al efectivo propuesto de IT-062 punto 4): «Poner lo que falta» completa una forma con lo que falta, sin pasarse', async () => {
    const m = await abrir(314.24);
    const efectivo = () => (campoPorEtiqueta(capa(), 'Efectivo') as HTMLInputElement).value;
    const poner = (clave: string) =>
      capa().querySelector(`[data-forma="${clave}"] [data-poner-falta]`) as HTMLButtonElement;
    await ponerImporte('Tarjeta', '100');
    expect(efectivo()).toBe('');
    expect(cobrar().disabled).toBe(true);
    expect(cobrar().textContent).toContain('Falta $214.24');
    poner('EFE').click();
    await new Promise((r) => setTimeout(r, 20));
    expect(efectivo()).toBe('214.24');
    // Con todo cubierto, ninguna forma tiene qué poner.
    expect(poner('TAR').disabled).toBe(true);
    await ponerImporte('Efectivo', '');
    poner('TAR').click();
    await new Promise((r) => setTimeout(r, 20));
    expect((campoPorEtiqueta(capa(), 'Tarjeta') as HTMLInputElement).value).toBe('314.24');
    await ponerImporte('Folio de aprobación (Tarjeta)', 'AUT1');
    expect(capa().querySelector('[data-cambio]')).toBeNull();
    expect(capa().querySelector('[data-estado-cobro]')?.getAttribute('data-estado')).toBe(
      'completo',
    );
    cobrar().closest('form')?.requestSubmit();
    await new Promise((r) => setTimeout(r, 20));
    expect(m.enviados[0]).toEqual([
      { pagoId: expect.any(String), formaPagoId: 'TAR', importe: 314.24, referencia: 'AUT1' },
    ]);
  });

  it('IT-515: el recuadro dice falta, completo, cambio o se pasa, y el botón cuánto falta', async () => {
    await abrir(314.24);
    const estado = () => capa().querySelector('[data-estado-cobro]')?.getAttribute('data-estado');
    const cifra = () => capa().querySelector('[data-estado-cifra]')?.textContent ?? '';
    expect(estado()).toBe('falta');
    expect(cifra()).toContain('314.24');
    await ponerImporte('Efectivo', '300');
    expect(estado()).toBe('falta');
    expect(cifra()).toContain('14.24');
    expect(cobrar().textContent).toContain('Falta $14.24');
    await ponerImporte('Efectivo', '314.24');
    expect(estado()).toBe('completo');
    expect(cobrar().textContent?.trim()).toBe('Cobrar');
    await ponerImporte('Efectivo', '500');
    expect(estado()).toBe('cambio');
    expect(cifra()).toContain('185.76');
    expect(cobrar().textContent).toContain('$185.76 de cambio');
    await ponerImporte('Efectivo', '');
    await ponerImporte('Tarjeta', '400');
    expect(estado()).toBe('se-pasa');
    expect(cifra()).toContain('85.76');
  });

  it('IT-515: con total cero y sin importes no se cobra ni se envía nada (como antes del cambio 8)', async () => {
    const m = await abrir(0);
    expect(cobrar().disabled).toBe(true);
    cobrar().closest('form')?.requestSubmit();
    await new Promise((r) => setTimeout(r, 20));
    expect(m.enviados).toEqual([]);
  });

  it('IT-515: en un cobro parcial el botón dice cuánto se cobra y cuánto queda', async () => {
    const m = await abrir(314.24, true);
    await ponerImporte('Efectivo', '100');
    expect(cobrar().textContent).toContain('Cobrar $100.00, quedan $214.24');
    cobrar().closest('form')?.requestSubmit();
    await new Promise((r) => setTimeout(r, 20));
    expect(m.enviados[0]).toEqual([
      { pagoId: expect.any(String), formaPagoId: 'EFE', importe: 100 },
    ]);
  });

  it('IT-062 punto 4: lo que la persona ya capturó en efectivo no se borra ni se ajusta al elegir otra forma', async () => {
    await abrir(314.24);
    await ponerImporte('Efectivo', '200');
    await ponerImporte('Tarjeta', '50');
    expect((campoPorEtiqueta(capa(), 'Efectivo') as HTMLInputElement).value).toBe('200');
    await ponerImporte('Tarjeta', '');
    expect((campoPorEtiqueta(capa(), 'Efectivo') as HTMLInputElement).value).toBe('200');
  });

  it('«1,5» no se acepta; más de dos decimales tampoco; cero tampoco', async () => {
    await abrir();
    await ponerImporte('Efectivo', '1,5');
    expect(ctx()).toContain('punto decimal');
    expect(cobrar().disabled).toBe(true);
    await ponerImporte('Efectivo', '10.123');
    expect(ctx()).toContain('dos decimales');
    await ponerImporte('Efectivo', '0');
    expect(ctx()).toContain('mayor que cero');
  });

  it('si no alcanza dice cuánto falta y no deja cobrar una venta nueva', async () => {
    await abrir(314.24);
    await ponerImporte('Efectivo', '300');
    expect(capa().querySelector('[data-falta]')?.textContent).toContain('14.24');
    expect(cobrar().disabled).toBe(true);
  });

  it('quedarse corto un centavo no cobra: ni el botón ni el envío del formulario (sin tolerancia)', async () => {
    const m = await abrir(314.24);
    await ponerImporte('Efectivo', '314.23');
    expect(capa().querySelector('[data-falta]')?.textContent).toContain('0.01');
    expect(cobrar().disabled).toBe(true);
    cobrar().closest('form')?.requestSubmit();
    await new Promise((r) => setTimeout(r, 20));
    expect(m.enviados).toEqual([]);
    await ponerImporte('Efectivo', '314.24');
    expect(cobrar().disabled).toBe(false);
  });

  it('un cobro parcial de un documento ya confirmado sí es válido y deja el resto pendiente', async () => {
    await abrir(314.24, true);
    await ponerImporte('Efectivo', '100');
    expect(cobrar().disabled).toBe(false);
  });

  it('CP-POS-56: sin espacio en el navegador no se cobra, y al liberarlo sí (DEC-195, DEC-196)', async () => {
    const m = await abrir();
    const escribirDeVerdad = Storage.prototype.setItem;
    const espia = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (
      this: Storage,
      k,
      v,
    ) {
      // Casi lleno: cabe un byte, pero no una anotación.
      if (k.startsWith('pestana.') || v.length < 100) return escribirDeVerdad.call(this, k, v);
      throw new DOMException('lleno', 'QuotaExceededError');
    });
    // El diálogo ya estaba abierto: se vuelve a preguntar antes de enviar.
    cobrar().closest('form')?.requestSubmit();
    await new Promise((r) => setTimeout(r, 20));
    expect(m.enviados).toEqual([]);
    expect(cobrar().disabled).toBe(true);
    expect(capa().querySelector('[data-sin-diario]')?.textContent).toContain('no se puede cobrar');
    espia.mockRestore();
    (capa().querySelector('[data-comprobar-diario]') as HTMLButtonElement).click();
    await new Promise((r) => setTimeout(r, 20));
    cobrar().closest('form')?.requestSubmit();
    await new Promise((r) => setTimeout(r, 20));
    expect(m.enviados.length).toBe(1);
  });

  it('axe con el diálogo abierto', async () => {
    await abrir();
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('el servidor sigue siendo la autoridad: usa solo lo que dice el catálogo para cambio y referencia', async () => {
    const ctl = configurarVen();
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    TestBed.inject(SuperposicionServicio).abrirDialogo(CobroDialogo, {
      titulo: 'Cobrar',
      datos: {
        controlador: new ControladorDeCobro(
          TestBed.inject(PosServicio),
          TestBed.inject(VentasServicio),
          () => 'ana',
        ),
        total: 100,
        moneda: 'MXN',
        etiquetaTotal: 'Total',
        parcial: false,
        enviar: async () => undefined,
        imprimir: () => undefined,
      } satisfies DatosDelDialogoDeCobro,
    });
    await new Promise((r) => setTimeout(r));
    responderFormas(ctl, [{ id: 'x', clave: 'VAL', descripcion: 'Vales', activo: true }]);
    await new Promise((r) => setTimeout(r, 20));
    // Sin `tipo` no es efectivo: no hay efectivo prellenado y un pago mayor al total no se acepta.
    expect((campoPorEtiqueta(capa(), 'Vales') as HTMLInputElement).value).toBe('');
    await ponerImporte('Vales', '150');
    expect(cobrar().disabled).toBe(true);
    void VEN;
    void POS;
  });
});

// El dueño de la pestaña vive en la memoria de sesión: cada prueba empieza sin nada guardado.
afterEach(() => sessionStorage.clear());

describe('IT-348 U2 (diseno-interfaz §9): el cambio se anuncia al registrar el cobro', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('la región viva existe antes de cobrar y después dice folio y cambio; «Nueva venta» lo describe', async () => {
    const m = await abrir(314.24);
    const region = capa().querySelector('[data-anuncio-cobro]')!;
    expect(region.getAttribute('aria-live')).toBe('polite');
    expect(region.textContent?.trim()).toBe('');
    const c = m.controlador as unknown as {
      fase: { set(v: string): void };
      resuelto: { set(v: object): void };
    };
    c.resuelto.set({ folio: 'A-000009', cambio: 185.76, saldoPorPagar: 0 });
    c.fase.set('registrado');
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-anuncio-cobro]')).toBe(region);
    expect(region.textContent).toContain('Cobro registrado, folio A-000009.');
    expect(region.textContent).toMatch(/Cambio .*185\.76/);
    const nueva = capa().querySelector('[data-nueva-venta]')!;
    const descrito = document.getElementById(nueva.getAttribute('aria-describedby') ?? '-');
    expect(descrito?.textContent).toContain('185.76');
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
