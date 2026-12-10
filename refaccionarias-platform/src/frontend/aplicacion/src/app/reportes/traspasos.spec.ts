import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import {
  DEF_DIFERENCIAS,
  DEF_EN_TRANSITO,
  DEF_TRASPASOS,
  DEF_VENTAS,
  DIFERENCIAS,
  EN_TRANSITO,
  VACIO_TRASPASOS,
  LISTA,
  REP,
  TRASPASOS,
} from './datos-de-prueba';
import { rutasReportes } from './rutas';

async function montar(url: string, concedidos: string[], lista: object) {
  const ctl = configurar(rutasReportes, { banderas: { rep: true } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisos(...concedidos) });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  const nav = h.navigateByUrl(url);
  for (let i = 0; i < 400; i++) {
    await new Promise((r) => setTimeout(r));
    const q = ctl.match(REP);
    if (q.length) {
      q[0].flush(lista);
      break;
    }
  }
  await nav;
  await asentar(h.fixture);
  return { ctl, el: h.fixture.nativeElement as HTMLElement, f: h.fixture };
}

const TODOS = LISTA(DEF_VENTAS, DEF_TRASPASOS, DEF_EN_TRANSITO, DEF_DIFERENCIAS);
const INV = ['rep.inventario.consultar'];
const de = (ctl: HttpTestingController, r: string) => ctl.match((q) => q.url === `${REP}/${r}`);
const hayColumna = (el: HTMLElement, t: string) =>
  [...el.querySelectorAll('th')].some((x) => x.textContent?.includes(t));

describe('Reportes de traspasos (IT-478, SPEC-REP-002 §5.2)', () => {
  afterEach(limpiar);

  it('la lista muestra los tres en el grupo Inventario con rep.inventario.consultar', async () => {
    const { el } = await montar('/reportes', INV, TODOS);
    for (const t of [
      'Traspasos entre sucursales',
      'Existencias en tránsito',
      'Diferencias de traspaso',
    ])
      expect(el.textContent).toContain(t);
    expect([...el.querySelectorAll('h3')].map((h) => h.textContent?.trim())).toEqual([
      'Ventas',
      'Inventario',
    ]);
  });

  it('solo rep.inventario.consultar basta para entrar a la sección', async () => {
    const { el } = await montar('/reportes', INV, LISTA(DEF_TRASPASOS));
    expect(el.textContent).toContain('Traspasos entre sucursales');
  });

  it('traspasos: manda estado tal cual; sucursal destino y producto (sin opciones) no aparecen', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/traspasos?desde=2026-12-01&hasta=2026-12-03&estado=recibido_parcial',
      INV,
      TODOS,
    );
    const q = de(ctl, 'traspasos');
    expect(q.length).toBe(1);
    expect(q[0].request.params.get('estado')).toBe('recibido_parcial');
    expect(q[0].request.params.has('sucursalDestinoId')).toBe(false);
    q[0].flush(TRASPASOS);
    await asentar(f);
    expect(el.textContent).toContain('TR-0001');
    expect(el.textContent).toContain('Estado');
    expect(el.textContent).not.toContain('Sucursal destino *');
    expect(el.querySelector('[data-filtro="sucursalDestinoId"]')).toBeNull();
  });

  it('el periodo termina hoy: «hasta» igual a hoy se manda', async () => {
    const { ctl } = await montar(
      '/reportes/traspasos?desde=2026-12-03&hasta=2026-12-03',
      INV,
      TODOS,
    );
    expect(de(ctl, 'traspasos').length).toBe(1);
  });

  it('una fecha futura en el periodo no se manda y se avisa', async () => {
    const { ctl, el } = await montar(
      '/reportes/traspasos?desde=2026-12-01&hasta=2999-01-01',
      INV,
      TODOS,
    );
    expect(de(ctl, 'traspasos').length).toBe(0);
    expect(el.querySelector('[data-error-filtros]')?.textContent ?? '').toContain(
      'no puede ser futura',
    );
  });

  it('en-transito: consulta al momento sin filtros de id', async () => {
    const { ctl } = await montar('/reportes/en-transito', INV, TODOS);
    const q = de(ctl, 'en-transito');
    expect(q.length).toBe(1);
    expect(q[0].request.params.has('sucursalDestinoId')).toBe(false);
  });

  it('CP-REP-61: sin cat.costo.consultar no hay columna ni total de costo aunque el servidor lo mande', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/diferencias-traspaso?desde=2026-12-01&hasta=2026-12-03',
      INV,
      TODOS,
    );
    de(ctl, 'diferencias-traspaso')[0].flush(DIFERENCIAS);
    await asentar(f);
    expect(el.textContent).toContain('TR-0002');
    for (const t of ['Costo de envío', 'Valor del faltante', 'Valor dañado'])
      expect(hayColumna(el, t)).toBe(false);
    for (const n of ['2,417.63', '2417.63', '531.29', '12.34'])
      expect(el.textContent).not.toContain(n);
  });

  it('CP-REP-61: con cat.costo.consultar aparecen costo de envío, valor del faltante y valor dañado', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/diferencias-traspaso?desde=2026-12-01&hasta=2026-12-03',
      [...INV, 'cat.costo.consultar'],
      TODOS,
    );
    de(ctl, 'diferencias-traspaso')[0].flush(DIFERENCIAS);
    await asentar(f);
    for (const t of ['Costo de envío', 'Valor del faltante', 'Valor dañado'])
      expect(hayColumna(el, t)).toBe(true);
    expect(el.textContent).toContain('2,417.63');
    expect(el.textContent).toContain('531.29');
  });

  it('error del servidor: 404 core.no_existe se muestra en su lugar', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/traspasos?desde=2026-12-01&hasta=2026-12-03',
      INV,
      TODOS,
    );
    de(ctl, 'traspasos')[0].flush(
      { codigo: 'core.no_existe', mensaje: 'No existe.' },
      { status: 404, statusText: 'Not Found' },
    );
    await asentar(f);
    expect(el.querySelector('[role="alert"]')).not.toBeNull();
    expect(el.textContent).not.toContain('TR-0001');
  });

  it('accesible (axe)', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/traspasos?desde=2026-12-01&hasta=2026-12-03',
      INV,
      TODOS,
    );
    de(ctl, 'traspasos')[0].flush(TRASPASOS);
    await asentar(f);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('en-transito: filtros de id sin opciones no se muestran y la tabla trae lo del servidor', async () => {
    const { ctl, el, f } = await montar('/reportes/en-transito', INV, TODOS);
    const q = de(ctl, 'en-transito');
    for (const k of ['sucursalDestinoId', 'conceptoId', 'categoriaId', 'marcaId'])
      expect(q[0].request.params.has(k)).toBe(false);
    q[0].flush(EN_TRANSITO);
    await asentar(f);
    expect(el.textContent).toContain('P-0001');
    expect(hayColumna(el, 'En tránsito')).toBe(true);
    expect(el.textContent).toContain('Buscar');
    expect(el.textContent).not.toContain('Marca *');
  });

  it('vacío: sin traspasos en el periodo se dice, sin filas', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/traspasos?desde=2026-12-01&hasta=2026-12-03',
      INV,
      TODOS,
    );
    de(ctl, 'traspasos')[0].flush(VACIO_TRASPASOS);
    await asentar(f);
    expect(el.querySelector('[data-vacio]')?.textContent ?? '').toContain('No hay movimientos');
    expect(el.textContent).not.toContain('TR-0001');
  });

  it('CP-REP-61: un orden por costo sin cat.costo.consultar no se manda ni se ofrece', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/diferencias-traspaso?desde=2026-12-01&hasta=2026-12-03&orden=-valorFaltante',
      INV,
      TODOS,
    );
    const q = de(ctl, 'diferencias-traspaso');
    expect(q.length).toBe(1);
    expect(q[0].request.params.has('orden')).toBe(false);
    q[0].flush(DIFERENCIAS);
    await asentar(f);
    const cabeceras = [...el.querySelectorAll('th')].map((t) => t.textContent ?? '');
    expect(cabeceras.length).toBeGreaterThan(0);
    for (const t of ['Costo de envío', 'Valor del faltante', 'Valor dañado'])
      expect(cabeceras.some((c) => c.includes(t))).toBe(false);
    // Ninguna cabecera ordenable (con botón o aria-sort) es de costo: no hay con qué pedir ese orden.
    const ordenables = [...el.querySelectorAll('th[aria-sort], th button')].map(
      (t) => t.textContent ?? '',
    );
    expect(ordenables.some((c) => /Valor|Costo/.test(c))).toBe(false);
  });

  it('con cat.costo.consultar el orden por costo se manda', async () => {
    const { ctl } = await montar(
      '/reportes/diferencias-traspaso?desde=2026-12-01&hasta=2026-12-03&orden=-valorFaltante',
      [...INV, 'cat.costo.consultar'],
      TODOS,
    );
    expect(de(ctl, 'diferencias-traspaso')[0].request.params.get('orden')).toBe('-valorFaltante');
  });

  it('teclado: el envío del formulario (lo que hace Enter en un filtro) consulta con el valor escrito y las flechas mueven el foco entre filas', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/diferencias-traspaso?desde=2026-12-01&hasta=2026-12-03',
      INV,
      TODOS,
    );
    de(ctl, 'diferencias-traspaso')[0].flush({
      ...DIFERENCIAS,
      datos: [DIFERENCIAS.datos[0], { ...DIFERENCIAS.datos[0], folio: 'TR-0003' }],
      total: 2,
    });
    await asentar(f);
    const filas = [...el.querySelectorAll<HTMLElement>('tbody tr')];
    expect(filas.length).toBe(2);
    filas[0].focus();
    filas[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
    await asentar(f);
    expect(document.activeElement).toBe(filas[1]);
    const campo = [...el.querySelectorAll('label, ui-campo')]
      .find((x) => x.textContent?.includes('Buscar'))
      ?.querySelector('input');
    expect(campo).toBeTruthy();
    campo!.value = 'pieza';
    campo!.dispatchEvent(new Event('input', { bubbles: true }));
    await asentar(f);
    expect(de(ctl, 'diferencias-traspaso').length).toBe(0);
    // Enter en un campo envía su formulario (envío implícito del navegador, que jsdom no simula): se pide igual.
    campo!.form!.requestSubmit();
    await asentar(f);
    const q = de(ctl, 'diferencias-traspaso');
    expect(q.length).toBe(1);
    expect(q[0].request.params.get('q')).toBe('pieza');
  });
});
