import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Precios } from './precios';

const P = `${API}/cat/precios`;
const MASIVO = `${P}/cambio-masivo`;
const LISTA = {
  id: 'l-1',
  clave: 'MOS',
  nombre: 'Lista de prueba',
  descripcion: null,
  monedaId: 'mxn',
  activa: true,
  version: 1,
};
const CAT = { id: 'cat-1', clave: 'C1', nombre: 'Categoría de prueba', activo: true, version: 1 };
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const RESULTADO = {
  huella: 'h-1',
  cambiados: 12,
  omitidos: [{ conceptoId: 'x', codigo: 'P-009', motivo: 'sin_precio' }],
  advertencias: [],
  vigenteDesde: '2026-12-02T00:00:00-06:00',
};

function instancia(e: Element): Record<string, { set(v: unknown): void }> {
  const g = (globalThis as unknown as { ng: { getComponent(e: Element): unknown } }).ng;
  return g.getComponent(e) as Record<string, { set(v: unknown): void }>;
}

async function montar() {
  const ctl = configurar();
  await conSesion(ctl, permisos('cat.precio.consultar', 'cat.precio.administrar'));
  const f = TestBed.createComponent(Precios);
  f.detectChanges();
  ctl.expectOne(`${API}/cat/listas-precio?pagina=1&tamano=200`).flush(pagina([LISTA]));
  await asentar(f);
  boton(f.nativeElement, 'Cambio masivo')?.click();
  await asentar(f);
  ctl.expectOne(`${API}/cat/categorias?pagina=1&tamano=200`).flush(pagina([CAT]));
  ctl.expectOne(`${API}/cat/marcas?pagina=1&tamano=200`).flush(pagina([]));
  await asentar(f);
  const form = instancia(panel().querySelector('app-cambio-masivo') as Element);
  form['listaPrecioId'].set('l-1');
  form['categoriaId'].set('cat-1');
  escribir(campoPorEtiqueta(panel(), 'Porcentaje (negativo baja el precio)'), '5');
  escribir(campoPorEtiqueta(panel(), 'Motivo'), 'alza del proveedor');
  await asentar(f);
  return { f, ctl, form };
}

describe('Cambio masivo de precios (IT-024; SPEC-CAT-001 §5.1 y §8, DEC-116 CAT decisión 6)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('la simulación previa es obligatoria: «Aplicar» está apagado y no envía nada sin simular', async () => {
    const m = await montar();
    const aplicar = panel().querySelector('[data-aplicar]') as HTMLButtonElement;
    expect(aplicar.disabled).toBe(true);
    aplicar.click();
    await asentar(m.f);
    m.ctl.expectNone(MASIVO);
    expect(panel().querySelector('[data-ayuda-simulacion]')).not.toBeNull();
  });

  it('simular manda simular:true con el ajuste y el redondeo; solo entonces se habilita aplicar, con otra operación', async () => {
    const m = await montar();
    boton(panel(), 'A .50')?.click();
    await asentar(m.f);
    (panel().querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    const sim = m.ctl.expectOne(MASIVO);
    expect(sim.request.body).toEqual({
      listaPrecioId: 'l-1',
      alcance: { categoriaId: 'cat-1' },
      ajuste: { tipo: 'porcentaje', valor: 5, redondeo: '0.50' },
      motivo: 'alza del proveedor',
      simular: true,
    });
    const claveSim = sim.request.headers.get('Idempotency-Key');
    expect(claveSim).toBeTruthy();
    sim.flush(RESULTADO);
    await asentar(m.f);
    expect(panel().querySelector('[data-resumen]')?.textContent).toContain('Se cambiarían 12');
    expect(panel().querySelector('[data-omitido]')?.textContent).toContain(
      'no tiene precio abierto',
    );
    const aplicar = panel().querySelector('[data-aplicar]') as HTMLButtonElement;
    expect(aplicar.disabled).toBe(false);
    aplicar.click();
    await asentar(m.f);
    const real = m.ctl.expectOne(MASIVO);
    expect(real.request.body.simular).toBe(false);
    expect(real.request.body.huella).toBe('h-1');
    expect(real.request.headers.get('Idempotency-Key')).not.toBe(claveSim);
    real.flush(RESULTADO);
    await asentar(m.f);
    expect(panel().querySelector('[data-resumen]')?.textContent).toContain('Se cambiaron 12');
    expect(panel().querySelector('[data-aplicar]')).toBeNull();
  });

  it('cambiar cualquier dato después de simular vuelve a exigir la simulación', async () => {
    const m = await montar();
    (panel().querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(MASIVO).flush(RESULTADO);
    await asentar(m.f);
    expect((panel().querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(false);
    escribir(campoPorEtiqueta(panel(), 'Porcentaje (negativo baja el precio)'), '8');
    await asentar(m.f);
    expect((panel().querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
    (panel().querySelector('[data-aplicar]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectNone(MASIVO);
  });

  it('valida en el cliente: sin criterio de alcance, sin valor o sin motivo no se llama al servidor', async () => {
    const m = await montar();
    m.form['categoriaId'].set(null);
    escribir(campoPorEtiqueta(panel(), 'Motivo'), '');
    escribir(campoPorEtiqueta(panel(), 'Porcentaje (negativo baja el precio)'), '');
    await asentar(m.f);
    (panel().querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectNone(MASIVO);
    expect(panel().textContent).toContain('Elige al menos un criterio');
    expect(panel().textContent).toContain('Escribe el valor del ajuste');
    expect(panel().textContent).toContain('Escribe el motivo');
  });

  it('todo o nada: si el servidor rechaza (negativo), se muestra el error y no queda aplicado', async () => {
    const m = await montar();
    (panel().querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(MASIVO).flush(RESULTADO);
    await asentar(m.f);
    (panel().querySelector('[data-aplicar]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(MASIVO)
      .flush({ codigo: 'cat.precio.negativo' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('negativo');
    expect(panel().querySelector('[data-aplicar]')).not.toBeNull();
    expect(panel().textContent).not.toContain('Cambio aplicado');
  });

  it('un alcance vacío (422) se explica', async () => {
    const m = await montar();
    (panel().querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(MASIVO)
      .flush({ codigo: 'cat.precio.cambio_masivo_vacio' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'no alcanza ningún concepto',
    );
  });

  it.each(['simulacion_requerida', 'simulacion_obsoleta'])(
    'el servidor responde 422 %s: se explica y se pide simular otra vez',
    async (codigo) => {
      const m = await montar();
      (panel().querySelector('[data-simular]') as HTMLElement).click();
      await asentar(m.f);
      m.ctl.expectOne(MASIVO).flush(RESULTADO);
      await asentar(m.f);
      (panel().querySelector('[data-aplicar]') as HTMLElement).click();
      await asentar(m.f);
      m.ctl
        .expectOne(MASIVO)
        .flush({ codigo: `cat.precio.${codigo}` }, { status: 422, statusText: 'x' });
      await asentar(m.f);
      expect(panel().querySelector('[data-error]')?.textContent).toContain('Simula de nuevo');
      expect((panel().querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
    },
  );

  it('axe: el panel del cambio masivo con su resultado', async () => {
    const m = await montar();
    (panel().querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(MASIVO).flush(RESULTADO);
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
