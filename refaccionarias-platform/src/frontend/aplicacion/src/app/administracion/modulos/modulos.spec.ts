import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton, conSesion, configurar, limpiar } from '../../../pruebas/aplicacion';
import { Modulos } from './modulos';

const LISTA = `${API}/core/modulos`;
const MODULOS = [
  { codigo: 'core', nombre: 'Núcleo', requiere: [], habilitado: true, obligatorio: true },
  {
    codigo: 'inv',
    nombre: 'Inventarios',
    requiere: ['core'],
    habilitado: true,
    obligatorio: false,
  },
  {
    codigo: 'ven',
    nombre: 'Ventas',
    requiere: ['core', 'inv'],
    habilitado: false,
    obligatorio: false,
  },
];

async function montar() {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(ctl, [{ permiso: 'core.modulo.habilitar', limite: null }]);
  const f = TestBed.createComponent(Modulos);
  f.detectChanges();
  ctl.expectOne(LISTA).flush(MODULOS);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
const confirmarDialogo = async (f: { detectChanges(): void }, texto: string) => {
  boton(document.querySelector('[role="alertdialog"]') as HTMLElement, texto)?.click();
  await asentar(f as never);
};

describe('Módulos (IT-020, alcance 8; SPEC-CORE-002 §5.1 y §6.4)', () => {
  afterEach(limpiar);

  it('lista los módulos con sus dependencias; el obligatorio no ofrece deshabilitar', async () => {
    const { el } = await montar();
    expect(el.querySelector('[data-modulo="ven"] [data-requiere]')?.textContent).toContain(
      'Núcleo, Inventarios',
    );
    expect(el.querySelector('[data-modulo="core"]')?.textContent).toContain('Obligatorio');
    expect(el.querySelector('[data-modulo="core"] button')).toBeNull();
  });

  it('habilitar pide confirmación y hace POST /habilitar con Idempotency-Key', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Habilitar Ventas')?.click();
    await asentar(f);
    ctl.expectNone(`${LISTA}/ven/habilitar`);
    await confirmarDialogo(f, 'Habilitar');
    const q = ctl.expectOne(`${LISTA}/ven/habilitar`);
    expect(q.request.method).toBe('POST');
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...MODULOS[2], habilitado: true });
    await asentar(f);
    expect(el.querySelector('[data-modulo="ven"]')?.textContent).toContain('Habilitado');
  });

  it('cancelar la confirmación no llama al servidor', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Deshabilitar Inventarios')?.click();
    await asentar(f);
    await confirmarDialogo(f, 'Cancelar');
    ctl.expectNone(`${LISTA}/inv/deshabilitar`);
  });

  it('422 dependencia_faltante, requerido_por y procesos_abiertos muestran su detalle', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Habilitar Ventas')?.click();
    await asentar(f);
    await confirmarDialogo(f, 'Habilitar');
    ctl
      .expectOne(`${LISTA}/ven/habilitar`)
      .flush(
        {
          codigo: 'core.modulo.dependencia_faltante',
          detalle: [{ campo: 'inv', mensaje: 'Requerido por la venta.' }],
        },
        { status: 422, statusText: 'x' },
      );
    await asentar(f);
    expect(el.querySelector('[data-error]')?.textContent).toContain('antes hay que habilitar');
    expect(el.querySelector('[data-detalle]')?.textContent).toContain('Inventarios');
    expect(el.querySelector('[data-detalle]')?.textContent).toContain('Requerido por la venta.');

    boton(el, 'Deshabilitar Inventarios')?.click();
    await asentar(f);
    await confirmarDialogo(f, 'Deshabilitar');
    ctl
      .expectOne(`${LISTA}/inv/deshabilitar`)
      .flush(
        {
          codigo: 'core.modulo.requerido_por',
          detalle: [{ campo: 'ven', mensaje: 'Ventas lo usa.' }],
        },
        { status: 422, statusText: 'x' },
      );
    await asentar(f);
    expect(el.querySelector('[data-error]')?.textContent).toContain('dependen de este');
    expect(el.querySelector('[data-detalle]')?.textContent).toContain('Ventas');

    boton(el, 'Deshabilitar Inventarios')?.click();
    await asentar(f);
    await confirmarDialogo(f, 'Deshabilitar');
    ctl.expectOne(`${LISTA}/inv/deshabilitar`).flush(
      {
        codigo: 'core.modulo.procesos_abiertos',
        detalle: [{ campo: 'inv', mensaje: '2 traspasos sin recibir' }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(f);
    expect(el.querySelector('[data-error]')?.textContent).toContain('procesos abiertos');
    const det = el.querySelector('[data-detalle]')?.textContent ?? '';
    expect(det).toContain('Inventarios');
    expect(det).toContain('2 traspasos sin recibir');
  });

  it('422 obligatorio se explica', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Deshabilitar Inventarios')?.click();
    await asentar(f);
    await confirmarDialogo(f, 'Deshabilitar');
    ctl
      .expectOne(`${LISTA}/inv/deshabilitar`)
      .flush({ codigo: 'core.modulo.obligatorio' }, { status: 422, statusText: 'x' });
    await asentar(f);
    expect(el.querySelector('[data-error]')?.textContent).toContain('obligatorio');
  });

  it('criterio 7: axe sin violaciones', async () => {
    const { el } = await montar();
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
