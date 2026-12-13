import { TestBed } from '@angular/core/testing';
import { CODIFICADOR_DE_FOTOS } from '@nucleo/taller';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, boton, conSesion, limpiar } from '../../pruebas/aplicacion';
import { configurarTaller, permisosTal } from './ayudas-de-prueba';
import { FotosDeIngreso } from './fotos';

const ARCHIVOS = '/api/v1/core/archivos';
const CODIFICADOR = {
  decodificar: async () => ({ ancho: 4000, alto: 3000 }),
  aJpeg: async () => new Blob([new Uint8Array([0xff, 0xd8, 0xff, 0xd9])], { type: 'image/jpeg' }),
};

async function montar() {
  const ctl = configurarTaller('o-1', [{ provide: CODIFICADOR_DE_FOTOS, useValue: CODIFICADOR }]);
  await conSesion(ctl, permisosTal('tal.orden.abrir'));
  const f = TestBed.createComponent(FotosDeIngreso);
  f.componentRef.setInput('ordenId', 'o-1');
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
async function elegir(m: Awaited<ReturnType<typeof montar>>, nombre: string) {
  const campo = m.el.querySelector('[data-fotos]') as HTMLInputElement;
  Object.defineProperty(campo, 'files', {
    configurable: true,
    value: [new File([new Uint8Array(5)], nombre, { type: 'image/png' })],
  });
  campo.dispatchEvent(new Event('change'));
  await asentar(m.f);
}

describe('Fotografías de ingreso en pantalla (IT-389, criterio 5)', () => {
  afterEach(() => limpiar());

  it('sube un JPEG a `tal_orden_ingreso` de la orden', async () => {
    const m = await montar();
    await elegir(m, 'frente.png');
    const r = m.ctl.expectOne(ARCHIVOS);
    const cuerpo = r.request.body as FormData;
    expect(cuerpo.get('entidad')).toBe('tal_orden_ingreso');
    expect(cuerpo.get('entidadId')).toBe('o-1');
    expect((cuerpo.get('archivo') as File).type).toBe('image/jpeg');
    r.flush({
      id: 'a',
      nombre: 'frente.jpg',
      tipo: 'image/jpeg',
      tamano: 4,
      creadoEn: '2026-12-06T10:00:00Z',
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-foto="subida"]')).not.toBeNull();
  });

  it('sin conexión se conserva con «Sin conexión con el servidor» y se reintenta con la misma clave', async () => {
    const m = await montar();
    await elegir(m, 'lado.png');
    const primera = m.ctl.expectOne(ARCHIVOS);
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(m.el.querySelector('[data-foto="error"]')?.textContent).toContain(
      'Sin conexión con el servidor',
    );
    expect(m.el.querySelector('[data-pendientes]')).not.toBeNull();
    boton(m.el, 'Reintentar')!.click();
    await asentar(m.f);
    const segunda = m.ctl.expectOne(ARCHIVOS);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    segunda.flush({
      id: 'a',
      nombre: 'lado.jpg',
      tipo: 'image/jpeg',
      tamano: 4,
      creadoEn: '2026-12-06T10:00:00Z',
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-pendientes]')).toBeNull();
  });

  it('pasa axe, con una fotografía en la lista', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await elegir(m, 'axe.png');
    m.ctl.expectOne(ARCHIVOS).error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('soloPendientes quita el campo de agregar (IT-574)', async () => {
    const m = await montar();
    m.f.componentRef.setInput('soloPendientes', true);
    await asentar(m.f);
    expect(m.el.querySelector('[data-fotos]')).toBeNull();
  });
});
