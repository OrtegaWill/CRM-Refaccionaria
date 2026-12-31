import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import type { WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  conSesion,
  configurar,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { TableroDeInicio } from './tablero-de-inicio';

/**
 * Inicio del diseño 2026-12: indicadores, lo que pide atención y accesos rápidos. Solo con datos que el sistema ya da, cada
 * pieza con su bandera y su permiso. Datos inventados.
 */
const BANDERAS = { venPos: true, cotizaciones: true, rep: true, fin: true, com: true, inv: true };

const CONTEXTO = {
  empresa: { id: 'e-1', nombre: 'Empresa de prueba' },
  sucursal: {
    id: 's-1',
    codigo: 'S1',
    nombre: 'Sucursal de prueba',
    zonaHoraria: 'America/Mexico_City',
  },
};

const reporte = (reporte: string, totales: Record<string, unknown>) => ({
  reporte,
  alcance: 'sucursal',
  generadoEn: '2026-12-22T12:00:00-06:00',
  moneda: 'MXN',
  columnas: [],
  datos: [],
  totales,
  avisos: [],
  pagina: 1,
  tamano: 1,
  total: 0,
});

async function esperar(
  ctl: HttpTestingController,
  url: string,
  extra?: (r: TestRequest) => boolean,
) {
  for (let i = 0; i < 400; i++) {
    const m = ctl.match((r) => r.url === url && (!extra || extra(new TestRequest(r, null!))));
    if (m.length) return m[0];
    await new Promise<void>((ok) => setTimeout(ok, 5));
  }
  throw new Error(`No llegó ${url}`);
}

async function montar(
  nombres: string[],
  banderas: Record<string, boolean> = BANDERAS,
  modulosDeLaPc?: string[],
) {
  const ctl = configurar([], { banderas });
  if (modulosDeLaPc) {
    const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await p;
    ctl
      .expectOne(`${API}/core/sesiones/permisos`)
      .flush({ permisos: permisos(...nombres), modulosDeLaPc });
    await Promise.resolve();
  } else await conSesion(ctl, permisos(...nombres));
  const f = TestBed.createComponent(TableroDeInicio);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  (await esperar(ctl, `${API}/core/sesiones/contexto`)).flush(CONTEXTO);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

const TODOS = [
  'ven.venta.crear',
  'ven.cotizacion.crear',
  'pos.cobro.registrar',
  'rep.ventas.consultar',
  'rep.caja.consultar',
  'rep.inventario.consultar',
  'com.compra.registrar',
  'inv.existencia.consultar',
];

describe('Inicio, diseño 2026-12', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-tablero-de-inicio').forEach((e) => e.remove());
  });

  async function responderTodo(m: Awaited<ReturnType<typeof montar>>, deDiaAnterior = true) {
    const ventas = await esperar(m.ctl, `${API}/rep/ventas`);
    expect(ventas.request.params.get('desde')).toBe(ventas.request.params.get('hasta'));
    ventas.flush(reporte('ventas', { documentos: 5, ventaNeta: 13726 }));
    const carteras = m.ctl.match((r) => r.url === `${API}/rep/cartera`);
    expect(carteras).toHaveLength(2);
    for (const c of carteras)
      c.flush(
        c.request.params.get('soloVencidos') === 'true'
          ? reporte('cartera', { clientes: 5, vencido: 21350, saldo: 21350 })
          : reporte('cartera', { clientes: 14, vencido: 21350, saldo: 68420 }),
      );
    (await esperar(m.ctl, `${API}/rep/por-agotarse`)).flush(
      reporte('por-agotarse', { productos: 8 }),
    );
    (await esperar(m.ctl, `${API}/pos/turnos/actual`)).flush({
      id: 't-1',
      caja: { id: 'cj-1', clave: 'C1', nombre: 'Caja 1' },
      cajero: { id: 'u-1', nombre: 'Cajera de prueba' },
      estado: 'abierto',
      abiertoEn: '2026-12-21T09:00:00-06:00',
      fondoInicial: 500,
      reaperturas: 0,
      deDiaAnterior,
      resumen: { cobros: 0, pendientesCapturados: 0 },
      version: 1,
    });
    const cot = await esperar(m.ctl, `${API}/ven/cotizaciones`);
    expect(cot.request.params.get('porVencer')).toBe('true');
    cot.flush({ datos: [], pagina: 1, tamano: 1, total: 2 });
    await asentar(m.f);
  }

  it('primer acceso: con la contraseña temporal sin cambiar no pide nada; al cambiarla, sí', async () => {
    const ctl = configurar([], { banderas: BANDERAS });
    await conSesion(ctl, permisos(...TODOS));
    const cambio = (
      TestBed.inject(SesionServicio) as unknown as {
        _debeCambiarContrasena: WritableSignal<boolean>;
      }
    )._debeCambiarContrasena;
    cambio.set(true);
    const f = TestBed.createComponent(TableroDeInicio);
    document.body.appendChild(f.nativeElement);
    f.detectChanges();
    await asentar(f);
    await new Promise<void>((ok) => setTimeout(ok, 30));
    expect(ctl.match(`${API}/core/sesiones/contexto`).length).toBe(0);
    expect(ctl.match((r) => r.url.startsWith(`${API}/rep/`)).length).toBe(0);
    // IT-1357: detrás del cuadro no se dice «Revisando…» ni queda un aviso vivo con texto.
    expect(f.nativeElement.textContent).not.toContain('Revisando…');
    expect(
      [...f.nativeElement.querySelectorAll('[aria-live]')].some((e: Element) =>
        e.textContent?.trim(),
      ),
    ).toBe(false);
    cambio.set(false);
    f.detectChanges();
    expect(f.nativeElement.textContent).toContain('Revisando…');
    (await esperar(ctl, `${API}/core/sesiones/contexto`)).flush(CONTEXTO);
    await asentar(f);
    expect(ctl.match((r) => r.url.startsWith(`${API}/rep/`)).length).toBeGreaterThan(0);
  });

  it('muestra los indicadores del día con cifras del servidor', async () => {
    const m = await montar(TODOS);
    await responderTodo(m);
    const ind = [...m.el.querySelectorAll('[data-indicador]')].map((x) =>
      x.textContent?.replace(/\s+/g, ' ').trim(),
    );
    expect(ind[0]).toContain('Vendido hoy');
    expect(ind[0]).toContain('$13,726.00');
    expect(ind[0]).toContain('5 ventas');
    expect(ind[1]).toContain('$68,420.00');
    expect(ind[1]).toContain('5 clientes con saldo vencido');
    expect(ind[2]).toContain('Productos por agotarse');
    expect(m.el.querySelector('[data-lugar]')?.textContent).toContain('Caja 1');
  });

  it('lo que pide atención: turno de otro día, cotizaciones, por agotarse y saldos vencidos, en ese orden', async () => {
    const m = await montar(TODOS);
    await responderTodo(m);
    const ids = [...m.el.querySelectorAll('.tarjeta')].map((x) => x.getAttribute('data-atencion'));
    expect(ids).toEqual(['turno', 'cotizaciones', 'agotarse', 'vencidos']);
    expect(m.el.querySelector('[data-atencion="turno"]')?.textContent).toContain(
      'Su turno de Caja 1 es de otro día',
    );
    expect(m.el.querySelector('[data-atencion="cotizaciones"]')?.textContent).toContain(
      '2 cotizaciones vencen hoy o mañana',
    );
    // IT-1282: los textos de las tarjetas en usted, literales.
    expect(m.el.querySelector('[data-atencion="turno"]')?.textContent).toContain(
      'Haga el corte para poder cobrar.',
    );
    expect(m.el.querySelector('[data-atencion="cotizaciones"]')?.textContent).toContain(
      'Llame al cliente o conviértalas en venta.',
    );
  });

  it('sin permisos de reportes no pide reportes ni pinta sus indicadores', async () => {
    const m = await montar(['ven.venta.crear', 'pos.cobro.registrar']);
    (await esperar(m.ctl, `${API}/pos/turnos/actual`)).flush(
      { codigo: 'pos.turno.no_abierto', mensaje: 'Sin turno' },
      { status: 404, statusText: 'Not Found' },
    );
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url.includes('/rep/'));
    m.ctl.expectNone((r) => r.url.includes('/ven/cotizaciones'));
    expect(m.el.querySelectorAll('[data-indicador]')).toHaveLength(0);
    expect(m.el.querySelector('[data-sin-atencion]')).not.toBeNull();
  });

  it('los accesos rápidos solo llevan a lo que el usuario puede abrir', async () => {
    const m = await montar(['ven.venta.crear']);
    await asentar(m.f);
    const accesos = [...m.el.querySelectorAll('[data-accesos] .acceso')].map((x) =>
      x.textContent?.trim(),
    );
    expect(accesos).toContain('Nueva venta');
    expect(accesos).not.toContain('Caja');
    expect(accesos.some((t) => t?.startsWith('Buscar cualquier cosa'))).toBe(true);
  });

  const DE_TALLER = ['tal.orden.consultar', 'tal.orden.consultar_todas', 'rep.taller.consultar'];
  const accesosDe = (el: HTMLElement) =>
    [...el.querySelectorAll('[data-accesos] .acceso')].map((x) => x.textContent?.trim());

  it('AC-1123-3: control, una PC que admite `tal` pide los datos del taller y enseña su acceso', async () => {
    const m = await montar(DE_TALLER, { ...BANDERAS, taller: true }, ['*']);
    await esperar(m.ctl, `${API}/rep/taller`);
    await esperar(m.ctl, `${API}/tal/tablero`);
    expect(accesosDe(m.el)).toContain('Taller');
  });

  it('AC-1123-3: en una PC de mostrador no hay tarjeta, indicador ni acceso de taller, ni se pide nada a /tal', async () => {
    // Los de «mostrador» (DEC-095): sin `tal`.
    const m = await montar(DE_TALLER, { ...BANDERAS, taller: true }, [
      'aut',
      'cat',
      'crm',
      'fis',
      'inv',
      'rep',
      'ter',
      'ven',
    ]);
    await new Promise<void>((ok) => setTimeout(ok, 30));
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url.startsWith(`${API}/tal`));
    m.ctl.expectNone(`${API}/rep/taller`);
    expect(m.el.querySelector('[data-indicador]')).toBeNull();
    expect(m.el.querySelector('[data-atencion="entregar"]')).toBeNull();
    expect(accesosDe(m.el)).not.toContain('Taller');
  });

  it('pasa axe', async () => {
    const m = await montar(TODOS);
    await responderTodo(m);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
