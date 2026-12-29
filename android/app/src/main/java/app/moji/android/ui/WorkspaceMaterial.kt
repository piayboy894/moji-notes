package app.moji.android.ui

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color

@Composable
internal fun frost(raised: Boolean = false): Color {
    val scheme = MaterialTheme.colorScheme
    return if (raised) scheme.surface.copy(alpha = .855f) else scheme.surfaceContainerLow.copy(alpha = .96f)
}

@Composable
internal fun searchColors() = OutlinedTextFieldDefaults.colors(
    unfocusedBorderColor = Color.Transparent,
    unfocusedContainerColor = MaterialTheme.colorScheme.onSurface.copy(alpha = .055f),
    focusedContainerColor = MaterialTheme.colorScheme.surface,
    focusedBorderColor = MaterialTheme.colorScheme.primary
)
