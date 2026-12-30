import { TestBed } from '@angular/core/testing';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { elegirOpcion, terceroBuscado } from '../../pruebas/inv';
import { ImpresionServicio } from '../ventas/impresion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { CLIENTE, FIN } from './datos-de-prueba';
import { EstadoDeCuenta, htmlDeEstadoDeCuenta } from './estado-cuenta';

/**
 * El instante de las 23:30 del 10 de noviembre del equipo, escrito con un desfase una hora por delante: el texto dice
 * «2026-11-11» en cualquier zona del ejecutor (UTC incluida).
 */
function instanteConTextoDelDiaSiguiente(): string {
  const f = new Date(2026, 10, 10, 23, 30);
  const desfase = -f.getTimezoneOffset() + 60;
  const pared = new Date(f.getTime() + desfase * 60_000).toISOString().slice(0, 19);
  const dos = (n: number) => String(n).padStart(2, '0');
  const abs = Math.abs(desfase);
  return `${pared}${desfase < 0 ? '-' : '+'}${dos(Math.floor(abs / 60))}:${dos(abs % 60)}`;
}

const FECHA = instanteConTextoDelDiaSiguiente();

const ESTADO = {
  tercero: { id: 't-1', nombre: 'Cliente de prueba' },
  linea: null,
  moneda: 'MXN',
  desde: null,
  hasta: null,
  saldoInicial: 0,
  movimientos: [
    {
      fecha: FECHA,
      tipo: 'cargo',
      documento: { id: 'dc-1', folio: 'A-000101' },
      referencia: null,
      cargo: 500,
      abono: 0,
      saldo: 500,
    },
  ],
  saldoFinal: 500,
  documentosAbiertos: [
    {
      id: 'dc-1',
      folio: 'A-000101',
      fechaDocumento: '2026-11-03',
      importe: 500,
      saldo: 500,
      vence: '2026-11-25',
      diasVencido: 0,
    },
  ],
  saldoFavor: { saldo: 0 },
  vencido: { bloqueado: false, importe: 0 },
  disponible: 0,
};

describe('IT-280: fechas del estado de cuenta (SPEC-FIN-001 §5.1, FR-FIN-005)', () => {
  it('el dato de prueba es el 11 en el texto y el 10 en el equipo', () => {
    expect(FECHA.slice(0, 10)).toBe('2026-11-11');
    expect(new Date(FECHA).getDate()).toBe(10);
  });

  it('impreso: el movimiento sale con el día del equipo; las fechas sin hora no se recorren', () => {
    const html = htmlDeEstadoDeCuenta(ESTADO as never);
    expect(html).toContain('<tr><td>2026-11-10</td>');
    expect(html).not.toContain('2026-11-11');
    expect(html).toContain('<td>2026-11-25</td>');
  });

  it('IT-768 impreso: cada encabezado declara scope y cada tabla tiene nombre; el texto no cambia', () => {
    const html = htmlDeEstadoDeCuenta(ESTADO as never);
    expect(html.match(/<th\b/g)).toHaveLength(10);
    expect(html.match(/<th scope="col"[ >]/g)).toHaveLength(10);
    expect(html).toContain('<table aria-label="Movimientos">');
    expect(html).toContain('<table aria-label="Documentos abiertos">');
    for (const t of ['Fecha', 'Movimiento', 'Documento', 'Cargo', 'Abono', 'Saldo']) {
      expect(html).toContain(`>${t}</th>`);
    }
    for (const t of ['Folio', 'Vence', 'Vencido']) {
      expect(html).toContain(`>${t}</th>`);
    }
  });

  it('pantalla: el movimiento sale con el día del equipo; las fechas sin hora no se recorren', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('fin.abono.registrar'));
    const f = TestBed.createComponent(EstadoDeCuenta);
    const esperar = () => asentar(f);
    f.detectChanges();
    await esperar();
    const el = f.nativeElement as HTMLElement;
    (await terceroBuscado(el, 'Cliente', esperar, ctl)).flush(pagina([CLIENTE], 20));
    await esperar();
    await elegirOpcion(esperar, el, 'Cliente', 'Cliente de prueba');
    boton(el, 'Consultar')?.click();
    await esperar();
    ctl.expectOne((r) => r.url === `${FIN}/por-cobrar/estado-cuenta/t-1`).flush(ESTADO);
    await esperar();
    expect(el.querySelector('[data-movimiento] td')?.textContent?.trim()).toBe('2026-11-10');
    const abierto = [...el.querySelectorAll('[data-abierto] td')].map((t) => t.textContent?.trim());
    expect(abierto.slice(1, 3)).toEqual(['2026-11-03', '2026-11-25']);
    limpiar();
  });
});

describe('IT-313 (E1): el estado de cuenta es de lo que dicen los filtros (SPEC-FIN-001 §5.1, FR-FIN-005)', () => {
  const OTRO = { ...CLIENTE, id: 't-2', nombre: 'Cliente de prueba dos' };
  const URL = `${FIN}/por-cobrar/estado-cuenta/t-1`;

  async function conClienteElegido() {
    const ctl = configurar();
    await conSesion(ctl, permisos('fin.abono.registrar'));
    const f = TestBed.createComponent(EstadoDeCuenta);
    const esperar = () => asentar(f);
    f.detectChanges();
    await esperar();
    const el = f.nativeElement as HTMLElement;
    (await terceroBuscado(el, 'Cliente', esperar, ctl)).flush(pagina([CLIENTE, OTRO], 20));
    await esperar();
    await elegirOpcion(esperar, el, 'Cliente', 'Cliente de prueba');
    boton(el, 'Consultar')?.click();
    await esperar();
    return { ctl, el, esperar };
  }
  const sinEstado = (el: HTMLElement) => {
    expect(el.querySelector('[data-resumen]')).toBeNull();
    expect(el.querySelector('[data-imprimir]')).toBeNull();
    expect(el.textContent).not.toContain('Cargando estado de cuenta');
  };

  afterEach(() => limpiar());

  it('la respuesta atrasada del cliente anterior no se pinta ni se imprime', async () => {
    const { ctl, el, esperar } = await conClienteElegido();
    const q = ctl.expectOne((r) => r.url === URL);
    await elegirOpcion(esperar, el, 'Cliente', 'Cliente de prueba dos');
    sinEstado(el);
    q.flush(ESTADO);
    await esperar();
    sinEstado(el);
  });

  it('al cambiar de cliente se quita lo que ya estaba pintado', async () => {
    const { ctl, el, esperar } = await conClienteElegido();
    ctl.expectOne((r) => r.url === URL).flush(ESTADO);
    await esperar();
    expect(el.querySelector('[data-resumen]')).not.toBeNull();
    await elegirOpcion(esperar, el, 'Cliente', 'Cliente de prueba dos');
    sinEstado(el);
  });

  for (const etiqueta of ['Desde (AAAA-MM-DD, opcional)', 'Hasta (AAAA-MM-DD, opcional)'])
    it(`cambiar «${etiqueta}» descarta lo pintado y lo que venía en camino`, async () => {
      const { ctl, el, esperar } = await conClienteElegido();
      const q = ctl.expectOne((r) => r.url === URL);
      escribir(campoPorEtiqueta(el, etiqueta), '2026-11-01');
      await esperar();
      q.flush(ESTADO);
      await esperar();
      sinEstado(el);
    });
});

describe('IT-639: el día «hasta» entra en el estado de cuenta (SPEC-FIN-001 §5.1, FR-FIN-005)', () => {
  const URL = `${FIN}/por-cobrar/estado-cuenta/t-1`;
  const DESDE = 'Desde (AAAA-MM-DD, opcional)';
  const HASTA = 'Hasta (AAAA-MM-DD, opcional)';

  // Zona fija (UTC−6 todo el año): en un ejecutor en UTC, el día del equipo y el de UTC no se distinguirían.
  beforeEach(() => vi.stubEnv('TZ', 'America/Mexico_City'));
  afterEach(() => {
    limpiar();
    vi.unstubAllEnvs();
  });

  async function consultarCon(desde: string, hasta: string) {
    const ctl = configurar();
    await conSesion(ctl, permisos('fin.abono.registrar'));
    const f = TestBed.createComponent(EstadoDeCuenta);
    const esperar = () => asentar(f);
    f.detectChanges();
    await esperar();
    const el = f.nativeElement as HTMLElement;
    (await terceroBuscado(el, 'Cliente', esperar, ctl)).flush(pagina([CLIENTE], 20));
    await esperar();
    await elegirOpcion(esperar, el, 'Cliente', 'Cliente de prueba');
    escribir(campoPorEtiqueta(el, DESDE), desde);
    escribir(campoPorEtiqueta(el, HASTA), hasta);
    boton(el, 'Consultar')?.click();
    await esperar();
    return { ctl, el, esperar };
  }

  /** El servidor devuelve los instantes que recibió; se imprime la página y se lee su encabezado. */
  async function encabezadoImpreso(m: Awaited<ReturnType<typeof consultarCon>>) {
    const q = m.ctl.expectOne((r) => r.url === URL);
    q.flush({
      ...ESTADO,
      desde: q.request.params.get('desde'),
      hasta: q.request.params.get('hasta'),
    });
    await m.esperar();
    const espiar = vi.spyOn(TestBed.inject(ImpresionServicio), 'imprimir').mockReturnValue(true);
    boton(m.el, 'Imprimir')?.click();
    await m.esperar();
    return /<p><strong>.*?<\/p>/.exec(espiar.mock.calls[0][0])?.[0];
  }

  it('manda el inicio de «desde» y el del día siguiente a «hasta»: el último día queda dentro', async () => {
    const m = await consultarCon('2026-11-01', '2026-11-30');
    const q = m.ctl.expectOne((r) => r.url === URL);
    expect(q.request.params.get('desde')).toBe('2026-11-01T06:00:00.000Z');
    expect(q.request.params.get('hasta')).toBe('2026-12-01T06:00:00.000Z');
    const limite = new Date(q.request.params.get('hasta') as string).getTime();
    // 23:30 del 30 en la zona del equipo cumple `fecha < hasta`.
    expect(new Date('2026-11-30T23:30:00-06:00').getTime()).toBeLessThan(limite);
    q.flush(ESTADO);
  });

  it('la impresión dice las fechas escritas, no los instantes que devuelve el servidor', async () => {
    const m = await consultarCon('2026-11-01', '2026-11-30');
    expect(await encabezadoImpreso(m)).toBe(
      '<p><strong>Cliente de prueba</strong> · 2026-11-01 a 2026-11-30</p>',
    );
  });

  it('IT-1276: si no se pudo imprimir, lo dice en usted', async () => {
    const m = await consultarCon('2026-11-01', '2026-11-30');
    m.ctl.expectOne((r) => r.url === URL).flush(ESTADO);
    await m.esperar();
    vi.spyOn(TestBed.inject(ImpresionServicio), 'imprimir').mockReturnValue(false);
    boton(m.el, 'Imprimir')?.click();
    await m.esperar();
    expect(m.el.querySelector('[data-error-impresion]')?.textContent?.trim()).toBe(
      'No se pudo imprimir. El estado de cuenta sigue aquí: vuelva a intentarlo.',
    );
  });

  it('solo «hasta»: se manda solo ese filtro y el 31 de diciembre pasa al 1 de enero', async () => {
    const m = await consultarCon('', '2026-12-31');
    const q = m.ctl.match((r) => r.url === URL);
    expect(q[0].request.params.keys()).toEqual(['hasta']);
    expect(q[0].request.params.get('hasta')).toBe('2027-01-01T06:00:00.000Z');
    q[0].flush(ESTADO);
  });

  it('solo «desde»: se manda solo ese filtro y la impresión llega a «hoy»', async () => {
    const m = await consultarCon('2026-11-01', '');
    expect(await encabezadoImpreso(m)).toBe(
      '<p><strong>Cliente de prueba</strong> · 2026-11-01 a hoy</p>',
    );
  });

  it('D3: «desde» posterior a «hasta» avisa y no consulta; el mismo día sí', async () => {
    const m = await consultarCon('2026-11-02', '2026-11-01');
    expect(m.el.querySelector('[data-error-fechas]')?.textContent).toContain(
      '«Desde» no puede ser posterior a «Hasta».',
    );
    m.ctl.expectNone((r) => r.url === URL);
    escribir(campoPorEtiqueta(m.el, HASTA), '2026-11-02');
    boton(m.el, 'Consultar')?.click();
    await m.esperar();
    m.ctl.expectOne((r) => r.url === URL).flush(ESTADO);
  });
});

describe('IT-1246: el descuento por liquidación en el estado de cuenta (SPEC-FIN-001 §15.6)', () => {
  /** El cargo, el abono en dinero y el descuento que lo liquidó, con el folio del abono en `referencia`. */
  const CON_DESCUENTO = {
    ...ESTADO,
    movimientos: [
      ...ESTADO.movimientos,
      {
        fecha: FECHA,
        tipo: 'abono',
        documento: { id: 'dc-1', folio: 'A-000101' },
        referencia: 'AB-0007',
        cargo: 0,
        abono: 437.5,
        saldo: 62.5,
      },
      {
        fecha: FECHA,
        tipo: 'descuento',
        documento: { id: 'dc-1', folio: 'A-000101' },
        referencia: 'AB-0007',
        cargo: 0,
        abono: 62.5,
        saldo: 0,
      },
    ],
    saldoFinal: 0,
    documentosAbiertos: [],
  };

  it('aceptación 8, impresión: «Descuento por liquidación» en la columna de abonos', () => {
    const html = htmlDeEstadoDeCuenta(CON_DESCUENTO as never);
    expect(html).toContain(
      '<td>Descuento por liquidación</td><td>A-000101</td><td class="c"></td><td class="c">$62.50</td><td class="c">$0.00</td>',
    );
    expect(html).toContain(
      '<td>Abono</td><td>A-000101</td><td class="c"></td><td class="c">$437.50</td>',
    );
  });

  it('aceptación 8, pantalla: «Descuento por liquidación» en la columna de abonos', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('fin.abono.registrar'));
    const f = TestBed.createComponent(EstadoDeCuenta);
    const esperar = () => asentar(f);
    f.detectChanges();
    await esperar();
    const el = f.nativeElement as HTMLElement;
    (await terceroBuscado(el, 'Cliente', esperar, ctl)).flush(pagina([CLIENTE], 20));
    await esperar();
    await elegirOpcion(esperar, el, 'Cliente', 'Cliente de prueba');
    boton(el, 'Consultar')?.click();
    await esperar();
    ctl.expectOne((r) => r.url === `${FIN}/por-cobrar/estado-cuenta/t-1`).flush(CON_DESCUENTO);
    await esperar();
    const filas = [...el.querySelectorAll('[data-movimiento]')].map((x) =>
      [...x.querySelectorAll('td')].map((t) => t.textContent?.trim()),
    );
    expect(filas[2].slice(1)).toEqual([
      'Descuento por liquidación',
      'A-000101',
      'AB-0007',
      '',
      '$62.50',
      '$0.00',
    ]);
    expect(filas[1][1]).toBe('Abono');
    limpiar();
  });
});
