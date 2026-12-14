import { bootstrapApplication } from '@angular/platform-browser';
import { Portal } from './portal';
import { configuracionDelPortal } from './portal.config';

// Sin trabajador de servicio (IT-635): el portal no se usa sin conexión.
bootstrapApplication(Portal, configuracionDelPortal).catch((err) => console.error(err));
