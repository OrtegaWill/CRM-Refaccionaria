import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { Parametros } from './parametros';

const LISTA = `${API}/core/parametros`;
const P = {
  codigo: 'ven.descuento.maximo',
  modulo: 'ven',
  descripcion: 'Descuento máximo sin autorización',
  tipo: 'entero',
  minimo: 0,
  maximo: 100,
  nivelesPermitidos: ['empresa', 'sucursal'],
  valorPorOmision: 5,
  valorEfectivo: 8,
  nivelEfectivo: 'empresa',
  valores: [{ nivel: 'empresa', nivelId: 'e-1', valor: 8, version: 3 }],
};
const pag = (datos: object[]) => ({ datos, pagina: 1, tamano: 50, total: datos.length });
const ficha = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const PUT = `${LISTA}/ven.descuento.maximo`;

async function conPanel() {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(ctl, [{ permiso: 'core.parametro.editar', limite: null }]);
  const f = TestBed.createComponent(Parametros);
  f.detectChanges();
  ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pag([P]));
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  boton(el, 'Editar ven.descuento.maximo')?.click();
  await asentar(f);
  return { f, ctl, el };
}
const campo = (n: string) => ficha().querySelector(`#valor-${n}`);

describe('Parámetros (IT-020, alcance 5; SPEC-CORE-002 §5.1, CP-CORE-54)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista el valor efectivo y su nivel, y el panel los repite', async () => {
    const { el } = await conPanel();
    expect(el.textContent).toContain('ven.descuento.maximo');
    expect(el.textContent).toContain('Empresa');
    expect(ficha().querySelector('[data-efectivo]')?.textContent).toContain('8');
    expect(ficha().querySelector('[data-nivel-efectivo]')?.textContent).toContain('Empresa');
    expect(ficha().querySelectorAll('[data-nivel]')).toHaveLength(2);
  });

  it('PUT con nivel, valor y la version de ese nivel; nunca un identificador', async () => {
    const { f, ctl } = await conPanel();
    escribir(campo('empresa'), '12');
    boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    const q = ctl.expectOne(PUT);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ nivel: 'empresa', valor: 12, version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      ...P,
      valorEfectivo: 12,
      valores: [{ nivel: 'empresa', nivelId: 'e-1', valor: 12, version: 4 }],
    });
    await asentar(f);
    expect(ficha().querySelector('[data-efectivo]')?.textContent).toContain('12');
  });

  it('un nivel sin excepción no manda version', async () => {
    const { f, ctl } = await conPanel();
    escribir(campo('sucursal'), '7');
    boton(ficha().querySelector('[data-nivel="sucursal"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    const q = ctl.expectOne(PUT);
    expect(q.request.body).toEqual({ nivel: 'sucursal', valor: 7 });
    q.flush(P);
  });

  it('valida tipo y rango en el cliente: no llama al servidor', async () => {
    const { f, ctl } = await conPanel();
    escribir(campo('empresa'), '150');
    boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    ctl.expectNone(PUT);
    expect(ficha().textContent).toContain('no puede ser mayor que 100');
    escribir(campo('empresa'), '2.5');
    boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    ctl.expectNone(PUT);
    expect(ficha().textContent).toContain('número entero');
  });

  it('quitar la excepción pide confirmación y manda valor null', async () => {
    const { f, ctl } = await conPanel();
    boton(
      ficha().querySelector('[data-nivel="empresa"]') as HTMLElement,
      'Quitar excepción',
    )?.click();
    await asentar(f);
    const alerta = document.querySelector('[role="alertdialog"]') as HTMLElement;
    boton(alerta, 'Quitar excepción')?.click();
    await asentar(f);
    const q = ctl.expectOne(PUT);
    expect(q.request.body).toEqual({ nivel: 'empresa', valor: null, version: 3 });
    q.flush({ ...P, valorEfectivo: 5, nivelEfectivo: 'omision', valores: [] });
    await asentar(f);
    expect(ficha().querySelector('[data-valor-nivel="empresa"]')?.textContent).toContain(
      'Sin excepción',
    );
    // Precisión 9: el nivel efectivo «omision» se muestra con su etiqueta.
    expect(ficha().querySelector('[data-nivel-efectivo]')?.textContent).toContain(
      'Valor por omisión',
    );
  });

  it('409 por versión: ofrece recargar y toma la versión vigente', async () => {
    const { f, ctl } = await conPanel();
    escribir(campo('empresa'), '12');
    boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    ctl.expectOne(PUT).flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('Otra persona cambió');
    boton(ficha(), 'Recargar')?.click();
    await asentar(f);
    ctl.expectOne(`${LISTA}?pagina=1&tamano=200&modulo=ven`).flush(
      pag([
        {
          ...P,
          valores: [{ nivel: 'empresa', nivelId: 'e-1', valor: 9, version: 7 }],
          valorEfectivo: 9,
        },
      ]),
    );
    await asentar(f);
    expect(ficha().querySelector('[data-efectivo]')?.textContent).toContain('9');
    escribir(campo('empresa'), '10');
    boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
    await asentar(f);
    expect((ctl.expectOne(PUT).request.body as { version: number }).version).toBe(7);
  });

  it('422 fuera_de_rango, nivel_no_permitido y tipo_invalido del servidor tienen su mensaje', async () => {
    const { f, ctl } = await conPanel();
    for (const [codigo, texto] of [
      ['core.parametro.fuera_de_rango', 'fuera del rango'],
      ['core.parametro.nivel_no_permitido', 'no admite una excepción'],
      ['core.parametro.tipo_invalido', 'no es del tipo'],
    ]) {
      escribir(campo('empresa'), '12');
      boton(ficha().querySelector('[data-nivel="empresa"]') as HTMLElement, 'Guardar')?.click();
      await asentar(f);
      ctl.expectOne(PUT).flush({ codigo }, { status: 422, statusText: 'x' });
      await asentar(f);
      expect(ficha().querySelector('[data-error]')?.textContent).toContain(texto);
    }
  });

  it('criterio 7: axe sin violaciones en la lista y en el panel', async () => {
    const { el } = await conPanel();
    expect(await violacionesAxe(el)).toEqual([]);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
