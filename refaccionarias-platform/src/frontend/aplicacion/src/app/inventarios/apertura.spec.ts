import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, boton, capa, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { INV, responderAlmacenes } from '../../pruebas/inv';
import { permisos } from '../../pruebas/ter-cat';
import { Apertura } from './apertura';

const resultado = (extra: object = {}) => ({
  id: 'ap-1',
  estado: 'simulada',
  almacenId: 'al-1',
  totalFilas: 2,
  filasCorrectas: 2,
  filasConError: 0,
  movimientosCreados: 0,
  errores: [],
  creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  ...extra,
});
const PERMISOS = ['inv.movimiento.registrar', 'cat.costo.consultar', 'inv.existencia.consultar'];

async function montar(p = PERMISOS) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Apertura);
  f.detectChanges();
  // Sin permiso la pantalla no instancia el selector: no hay almacenes que leer.
  if (p.includes('cat.costo.consultar')) responderAlmacenes(ctl);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function elegirAlmacenYArchivo(
  m: Awaited<ReturnType<typeof montar>>,
  nombre = 'existencia.csv',
) {
  const f = m.el.querySelector('[data-archivo]') as HTMLInputElement;
  const archivo = new File(['codigo,cantidad,costo_unitario\nX,1,2'], nombre, { type: 'text/csv' });
  Object.defineProperty(f, 'files', { value: [archivo], configurable: true });
  f.dispatchEvent(new Event('change'));
  (m.el.querySelector('ui-selector [role="combobox"]') as HTMLElement).click();
  await asentar(m.f);
  (capa().querySelector('[role="option"]') as HTMLElement).click();
  await asentar(m.f);
}

describe('Existencia inicial (IT-030; SPEC-INV-001 §5.1, FR-INV-014, DEC-122 y DEC-127)', () => {
  afterEach(limpiar);

  it('explica las columnas de la plantilla y que solo se acepta .csv', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('costo_unitario');
    expect(t).toContain('.csv');
    expect(boton(m.el, 'Descargar plantilla')).not.toBeNull();
  });

  it('criterio 3: sin cat.costo.consultar la pantalla no se ofrece (cada entrada lleva su costo)', async () => {
    const m = await montar(['inv.movimiento.registrar']);
    expect(m.el.textContent).toContain('No tienes permiso para cargar la existencia inicial');
    expect(m.el.querySelector('[data-archivo]')).toBeNull();
  });

  it('simula primero: multiparte con archivo, almacenId y simular=true; aplicar solo tras simular sin errores', async () => {
    const m = await montar();
    await elegirAlmacenYArchivo(m);
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
    (m.el.querySelector('[data-simular]') as HTMLButtonElement).click();
    await asentar(m.f);
    const s = m.ctl.expectOne(`${INV}/aperturas`);
    const f = s.request.body as FormData;
    expect(f.get('almacenId')).toBe('al-1');
    expect(f.get('simular')).toBe('true');
    expect(s.request.headers.get('Idempotency-Key')).toBeTruthy();
    s.flush(resultado({ huella: 'h-1' }));
    await asentar(m.f);
    expect(m.el.querySelector('[data-resumen]')?.textContent).toContain('2 correctas');
    (m.el.querySelector('[data-aplicar]') as HTMLButtonElement).click();
    await asentar(m.f);
    const a = m.ctl.expectOne(`${INV}/aperturas`);
    expect((a.request.body as FormData).get('simular')).toBe('false');
    expect((a.request.body as FormData).get('huella')).toBe('h-1');
    expect(a.request.headers.get('Idempotency-Key')).toBeTruthy();
    a.flush(resultado({ estado: 'aplicada', movimientosCreados: 2 }));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Existencia inicial aplicada');
  });

  it('la plantilla la da el servidor: GET /inv/aperturas/plantilla', async () => {
    const m = await montar();
    boton(m.el, 'Descargar plantilla')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/aperturas/plantilla`);
    expect(q.request.method).toBe('GET');
    q.flush(new Blob(['codigo,cantidad,costo_unitario']));
  });

  it('DEC-129 punto 5: sin la huella de la simulación no se puede aplicar', async () => {
    const m = await montar();
    await elegirAlmacenYArchivo(m);
    (m.el.querySelector('[data-simular]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/aperturas`).flush(resultado());
    await asentar(m.f);
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('una simulación obsoleta se dice y obliga a simular otra vez', async () => {
    const m = await montar();
    await elegirAlmacenYArchivo(m);
    (m.el.querySelector('[data-simular]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/aperturas`).flush(resultado({ huella: 'h-1' }));
    await asentar(m.f);
    (m.el.querySelector('[data-aplicar]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/aperturas`)
      .flush({ codigo: 'inv.apertura.simulacion_obsoleta' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')?.textContent).toContain('Simula de nuevo');
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('con errores por fila no se puede aplicar y se listan fila, columna y error', async () => {
    const m = await montar();
    await elegirAlmacenYArchivo(m);
    (m.el.querySelector('[data-simular]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/aperturas`).flush(
      resultado({
        filasCorrectas: 1,
        filasConError: 1,
        errores: [
          {
            fila: 3,
            columna: 'costo_unitario',
            codigo: 'inv.movimiento.costo_requerido',
            mensaje: 'Falta el costo',
          },
        ],
      }),
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-fila-error]')?.textContent).toContain('Falta el costo');
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('un producto con movimientos se dice con su texto', async () => {
    const m = await montar();
    await elegirAlmacenYArchivo(m);
    (m.el.querySelector('[data-simular]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/aperturas`)
      .flush({ codigo: 'inv.apertura.concepto_con_movimientos' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')?.textContent).toContain(
      'sin movimientos en ese almacén',
    );
  });

  it('un archivo que no es .csv se rechaza sin enviarlo', async () => {
    const m = await montar();
    const f = m.el.querySelector('[data-archivo]') as HTMLInputElement;
    Object.defineProperty(f, 'files', {
      value: [new File(['x'], 'existencia.xlsx')],
      configurable: true,
    });
    f.dispatchEvent(new Event('change'));
    await asentar(m.f);
    expect(m.el.querySelector('[data-rechazo]')?.textContent).toContain('.csv');
    expect((m.el.querySelector('[data-simular]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('sin almacén elegido no se envía', async () => {
    const m = await montar();
    const f = m.el.querySelector('[data-archivo]') as HTMLInputElement;
    Object.defineProperty(f, 'files', { value: [new File(['x'], 'e.csv')], configurable: true });
    f.dispatchEvent(new Event('change'));
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLButtonElement).click();
    await asentar(m.f);
    expect(m.el.textContent).toContain('Elige el almacén');
    m.ctl.expectNone(`${INV}/aperturas`);
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
