package app.moji.android.ui

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.LinearOutSlowInEasing
import androidx.compose.animation.core.tween
import androidx.compose.foundation.layout.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.SaveableStateHolder
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.positionInWindow
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp
import app.moji.android.*
import app.moji.android.data.*

@Composable fun RecordWorkspace(
    vm: MojiViewModel, s: AppState, active: Note?, activity: MainActivity,
    twoPane: Boolean, posture: WindowPosture, overviewStates: SaveableStateHolder,
    detailActions: @Composable RowScope.() -> Unit, editBook: (Notebook) -> Unit, export: (Note) -> Unit, openNavigation: (() -> Unit)?
) {
    var contentX by remember { mutableFloatStateOf(0f) }
    val density = LocalDensity.current
    // One live subtree keeps its WebView, keyboard and scroll state. Only a
    // change between overview and editor moves it. Typing never restarts it.
    val detail = active != null
    val offset = remember { Animatable(0f) }
    var lastDetail by remember { mutableStateOf(detail) }
    LaunchedEffect(detail) {
        if (lastDetail == detail) return@LaunchedEffect
        lastDetail = detail
        offset.snapTo(if (detail) 1f else -1f)
        offset.animateTo(0f, tween(if (detail) 180 else 145, easing = LinearOutSlowInEasing))
    }
    BoxWithConstraints(Modifier.fillMaxSize().onGloballyPositioned { contentX = it.positionInWindow().x }
        .clipToBounds().graphicsLayer {
            translationX = 14.dp.toPx() * offset.value
            alpha = 1f - .16f * kotlin.math.abs(offset.value)
        }) {
        val seam = posture.hingeLeft?.let { with(density) { (it - contentX).toDp() } }
        val listWidth = if (posture.separating && seam != null && seam > 180.dp && seam < maxWidth - 260.dp) seam else if (maxWidth > 1200.dp) 320.dp else 276.dp
        val gap = if (posture.separating && seam == listWidth) with(density) { posture.hingeWidth.toDp().coerceAtLeast(8.dp) } else 1.dp
        key(s.view, twoPane, posture.separating) {
            if (active == null) {
                overviewStates.SaveableStateProvider("overview-${s.view}") {
                    NoteList(vm, s, Modifier.testTag("notebook-overview"), editBook, overview = true)
                }
            } else if (twoPane) {
                Row(Modifier.fillMaxSize()) {
                    NoteList(vm, s, Modifier.width(listWidth), editBook, openNavigation = openNavigation, detailActions = detailActions)
                    if (gap > 1.dp) Spacer(Modifier.width(gap))
                    EditorScreen(vm, s, active, activity, export, Modifier.weight(1f))
                }
            } else {
                EditorScreen(vm, s, active, activity, export, showBack = true, back = vm::clearSelection, openNavigation = openNavigation)
            }
        }
    }
}
