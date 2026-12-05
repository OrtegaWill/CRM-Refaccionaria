import { TestBed } from '@angular/core/testing';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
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

  it('pantalla: el movimiento sale con el día del equipo; las fechas sin hora no se recorren', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('fin.abono.registrar'));
    const f = TestBed.createComponent(EstadoDeCuenta);
    const esperar = () => asentar(f);
    f.detectChanges();
    await esperar();
    const el = f.nativeElement as HTMLElement;
    escribir(el.querySelector('app-selector-tercero ui-busqueda input'), 'Cliente');
    await new Promise((r) => setTimeout(r, 400));
    await esperar();
    ctl.expectOne((r) => r.url === `${API}/ter/terceros`).flush(pagina([CLIENTE], 20));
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
    escribir(el.querySelector('app-selector-tercero ui-busqueda input'), 'Cliente');
    await new Promise((r) => setTimeout(r, 400));
    await esperar();
    ctl.expectOne((r) => r.url === `${API}/ter/terceros`).flush(pagina([CLIENTE, OTRO], 20));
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
