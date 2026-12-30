import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { configurar, limpiar } from '../../../pruebas/aplicacion';
import { CodigoPc, DatosDeCodigo, SecretoDeUnaVez } from './codigo-pc';

describe('CodigoPc: el código se muestra una sola vez (IT-017, criterio 6; BR-SYN-002)', () => {
  afterEach(limpiar);

  async function abrir(secreto: SecretoDeUnaVez, enGuion?: boolean, enMovil?: boolean) {
    configurar();
    const ref = TestBed.inject(SuperposicionServicio).abrirDialogo<void, DatosDeCodigo>(CodigoPc, {
      titulo: 'Código de Caja 2',
      datos: { nombre: 'Caja 2', venceEn: '2026-12-01T10:15:00Z', secreto, enGuion, enMovil },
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

  /** Texto del aviso, con los espacios del HTML juntados. */
  const aviso = () => (document.querySelector('ui-aviso')?.textContent ?? '').replace(/\s+/g, ' ');

  it('IT-1064: en el programa de Windows nombra autorizar-equipo y su guía, sin «guion»', async () => {
    await abrir({ valor: '48215937' }, true);
    expect(aviso()).toContain(
      'Escríbalo en Caja 2 al correr el programa autorizar-equipo (lo explica la guía «Autorizar equipos»).',
    );
    expect(aviso()).not.toContain('Activar esta computadora');
    expect(aviso()).not.toMatch(/guion/i);
  });

  it('IT-1118: en un teléfono o tableta manda a /autorizar-equipo, aunque también venga enGuion', async () => {
    await abrir({ valor: '48215937' }, true, true);
    expect(aviso()).toContain(
      'Escríbalo en el teléfono o tableta Caja 2: abra ahí la dirección del sistema seguida de /autorizar-equipo (en iPhone o iPad con Safari; en Android con Chrome). Antes, el equipo debe confiar en el servidor de la sucursal.',
    );
    expect(aviso()).toContain('Se usa una sola vez.');
    expect(aviso()).not.toContain('programa');
    expect(aviso()).not.toContain('Activar esta computadora');
  });

  it('IT-1064: sin programa sigue la pantalla «Activar esta computadora»', async () => {
    await abrir({ valor: '48215937' });
    expect(aviso()).toContain('Escríbalo en Caja 2, en la pantalla «Activar esta computadora».');
    expect(aviso()).not.toContain('autorizar-equipo');
  });
});
