// Toasts no padrão do sistema (IconNotification da Untitled UI), no canto
// superior direito (Toaster em main.tsx):
//   notify.success → verde com check (deu certo)
//   notify.warning → amarelo com alerta (aviso, validação ou falha)
//   notify.error   → vermelho (ação destrutiva concluída, ex.: exclusão)
import { toast } from "sonner";
import { IconNotification } from "@/components/application/notifications/notifications";

type Color = "success" | "warning" | "error";

function show(color: Color, title: string, description?: string) {
    return toast.custom((t) => <IconNotification title={title} description={description} color={color} hideDismissLabel onClose={() => toast.dismiss(t)} />);
}

export const notify = {
    success: (title: string, description?: string) => show("success", title, description),
    warning: (title: string, description?: string) => show("warning", title, description),
    error: (title: string, description?: string) => show("error", title, description),
};
