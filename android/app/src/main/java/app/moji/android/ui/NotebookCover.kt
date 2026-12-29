package app.moji.android.ui

import androidx.compose.foundation.clickable
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.*
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import app.moji.android.data.Notebook

@Composable fun NotebookCard(book: Notebook, count: Int, open: () -> Unit, edit: () -> Unit, modifier: Modifier = Modifier) {
    val first = color(book.color)
    val last = if (book.colorEnd.isBlank()) first else color(book.colorEnd)
    val spine = lerp(lerp(first, last, .5f), Color.Black, .16f)
    val ink = lerp(first, Color.Black, .67f)
    BoxWithConstraints(
        modifier.widthIn(max = 218.dp).fillMaxWidth().heightIn(min = 162.dp)
            .clickable(onClick = open).testTag("book-${book.mode.name}")
    ) {
        val corner = RoundedCornerShape(15.dp)
        Box(Modifier.matchParentSize().padding(top = 8.dp).background(spine, corner))
        Box(Modifier.matchParentSize().padding(start = 2.dp, top = 6.dp, end = 2.dp, bottom = 2.dp)
            .background(Color.White, corner))
        Box(Modifier.matchParentSize().padding(bottom = 7.dp).clip(corner)
            .background(Brush.linearGradient(listOf(lerp(first, Color.White, .78f), lerp(last, Color.White, .4f))))) {
            Canvas(Modifier.fillMaxSize()) {
                val seam = 11.dp.toPx()
                drawRect(Brush.horizontalGradient(listOf(spine.copy(alpha = .26f), Color.White.copy(alpha = .08f)), endX = seam),
                    size = Size(seam, size.height))
                drawLine(spine.copy(alpha = .42f), Offset(seam, 0f), Offset(seam, size.height), 1.dp.toPx())
                val edge = seam + 1.dp.toPx()
                drawLine(Color.White.copy(alpha = .72f), Offset(edge, 0f), Offset(edge, size.height), 1.dp.toPx())
                val x = size.width - 26.dp.toPx()
                val tab = Path().apply {
                    moveTo(x, 0f)
                    relativeLineTo(11.dp.toPx(), 0f)
                    relativeLineTo(0f, 26.dp.toPx())
                    relativeLineTo(-5.5.dp.toPx(), -4.dp.toPx())
                    relativeLineTo(-5.5.dp.toPx(), 4.dp.toPx())
                    close()
                }
                drawPath(tab, spine)
            }
        }
        Column(Modifier.fillMaxWidth().padding(start = 23.dp, end = 12.dp, top = 16.dp, bottom = 23.dp)) {
            Box(Modifier.size(36.dp).background(Color.White.copy(alpha = .48f), RoundedCornerShape(11.dp)),
                contentAlignment = Alignment.Center) { Icon(notebookIcon(book), null, Modifier.size(20.dp), tint = ink) }
            Spacer(Modifier.height(17.dp))
            Text(book.name, fontSize = 17.sp, lineHeight = 22.sp, fontWeight = FontWeight.SemiBold, color = ink,
                minLines = 2, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Spacer(Modifier.height(4.dp))
            Text("$count 条记录", style = MaterialTheme.typography.labelSmall, color = ink)
        }
        IconButton(onClick = edit, modifier = Modifier.align(Alignment.TopEnd).padding(end = 29.dp, top = 9.dp).size(44.dp)) {
            Icon(MojiIcons.MoreHoriz, "编辑记事本", Modifier.size(18.dp), tint = ink)
        }
    }
}

@Composable fun AddNotebookCard(create: () -> Unit) {
    val stroke = MaterialTheme.colorScheme.outline
    Box(Modifier.widthIn(max = 218.dp).fillMaxWidth().height(162.dp).testTag("add-notebook-card")
        .clip(RoundedCornerShape(15.dp)).background(frost()).clickable(onClick = create)
        .semantics { contentDescription = "新建记事本" }, contentAlignment = Alignment.Center) {
        Canvas(Modifier.fillMaxSize()) {
            drawRoundRect(stroke, cornerRadius = CornerRadius(15.dp.toPx()),
                style = Stroke(width = 2.dp.toPx(), pathEffect = PathEffect.dashPathEffect(floatArrayOf(8.dp.toPx(), 6.dp.toPx()))))
        }
        Icon(MojiIcons.Add, null, Modifier.size(28.dp), tint = MaterialTheme.colorScheme.primary)
    }
}

fun notebookPaper(value:Color):Color {var result=lerp(value,Color.White,.12f);while(result.luminance()<.45f)result=lerp(result,Color.White,.08f);return result}
fun notebookSwatch(start:String,end:String):Brush=if(end.isBlank())SolidColor(color(start))else Brush.linearGradient(listOf(notebookPaper(color(start)),notebookPaper(color(end))))
