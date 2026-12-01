import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { configurar, limpiar } from '../../../pruebas/aplicacion';
import { CodigoPc, DatosDeCodigo, SecretoDeUnaVez } from './codigo-pc';

describe('CodigoPc: el código se muestra una sola vez (IT-017, criterio 6; BR-SYN-002)', () => {
  afterEach(limpiar);

  async function abrir(secreto: SecretoDeUnaVez) {
    configurar();
    const ref = TestBed.inject(SuperposicionServicio).abrirDialogo<void, DatosDeCodigo>(CodigoPc, {
      titulo: 'Código de Caja 2',
      datos: { nombre: 'Caja 2', venceEn: '2026-12-01T10:15:00Z', secreto },
    });
    await new Promise((r) => setTimeout(r));
    return ref;
  }

  it('al abrirse toma el código y deja la cajita en null; lo muestra con su vencimiento', async () => {
    const secreto: SecretoDeUnaVez = { valor: '48215937' };
    await abrir(secreto);
    expect(secreto.valor).toBeNull();
    expect(document.querySelector('[data-codigo]')?.textContent).toBe('48215937');
    expect(document.querySelector('[data-vencimiento]')?.textContent).toContain('Vence el');
  });

  it('al cerrarse se vacía y no queda en la pantalla', async () => {
    const secreto: SecretoDeUnaVez = { valor: '48215937' };
    const ref = await abrir(secreto);
    ref.cerrar();
    await new Promise((r) => setTimeout(r));
    expect(document.querySelector('[data-codigo]')).toBeNull();
    expect(document.body.textContent).not.toContain('48215937');
  });
});
