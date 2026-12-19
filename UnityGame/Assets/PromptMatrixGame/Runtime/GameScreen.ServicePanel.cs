using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private int? employeePage;
        private const int EmployeesPerPage = 3;

        private void RenderSeating(RectTransform desk, RectTransform nav)
        {
            Caption(Area(desk, "Title", .05f, .035f, .9f, .06f), "◇　01 番席へご案内　◇", 23, Pine, true);
            Fill(Area(desk, "GuestCard", .065f, .11f, .87f, .135f), new Color32(247, 229, 191, 255));
            Caption(Area(desk, "Guest", .08f, .114f, .84f, .063f), session.Customer.name + " 様", 24, Ink, true);
            Caption(Area(desk, "Preferences", .08f, .175f, .84f, .066f), "好み　" + session.CustomerPreferences, 18, Ink);

            var staff = session.Employees;
            int pages = (staff.Length + EmployeesPerPage - 1) / EmployeesPerPage;
            int page = employeePage ?? Array.IndexOf(staff, session.Employee) / EmployeesPerPage;
            if (pages > 1)
                Pager(desk, "Staff", .257f, page, pages, i => employeePage = i);
            Caption(Area(desk, "StaffHeading", .2f, .26f, .6f, .06f),
                pages > 1 ? $"担当候補　{page+1}/{pages}" : "担当候補", 20, Pine, true);

            int start = page * EmployeesPerPage;
            for (int i = start; i < Math.Min(staff.Length, start + EmployeesPerPage); i++)
            {
                var person = staff[i];
                bool selected = person == session.Employee;
                bool matches = person.feature_ids.Intersect(session.Customer.preferred_feature_ids).Any();
                var row = Area(desk, "Staff:" + person.character_id, .065f, .33f + (i-start)*.08f, .87f, .072f);
                Fill(row, selected ? Pine : new Color32(249, 235, 205, 255));
                Rim(row, Brass, 1);
                Caption(Area(row, "Name", .02f, .02f, .57f, .96f), (selected ? "● " : "○ ") + person.name,
                    19, selected ? Paper : Ink, selected);
                Caption(Area(row, "Affinity", .6f, .02f, .38f, .96f),
                    matches ? "好み一致" : "一致なし", 16, selected ? Brass : Pine, matches);
                var button = row.gameObject.AddComponent<Button>();
                button.targetGraphic = row.GetComponent<Image>();
                button.onClick.AddListener(() =>
                {
                    if (!button.isActiveAndEnabled) return;
                    session.Select(person, session.Customer, session.Interaction);
                    Refresh();
                });
            }
            Caption(Area(desk, "Match", .07f, .573f, .86f, .065f),
                "一致した特徴　" + session.MatchingFeatures, 17, Ink);
            Fill(Area(desk, "Rule", .09f, .65f, .82f, .002f), Brass);
            int index = Array.IndexOf(session.Interactions, session.Interaction);
            int count = session.Interactions.Length;
            Caption(Area(desk, "Type", .07f, .66f, .86f, .05f), $"交流の種類　{index+1}/{count}", 18, Pine);
            if (count > 1)
                Pager(desk, "Interaction", .724f, index, count,
                    i => session.Select(session.Employee, session.Customer, session.Interactions[i]));
            Caption(Area(desk, "InteractionName", .215f, .72f, .57f, .08f), session.Interaction.name, 22, Ink, true);

            var revision = serviceV2?.Revision;
            var confirm = Area(desk, "Seat", .065f, .835f, .87f, .115f);
            Sign(confirm, "配席して開始", session.CanStart ? Pine : new Color32(197, 192, 178, 255), () => {
                if (revision.HasValue) serviceV2.Seat(revision.Value, session.Employee, session.Interaction);
                else service.Seat();
            });
            confirm.GetComponent<Button>().interactable = session.CanStart;
            string status = !session.CanStart ? "通常交流に使える素材がありません。担当か交流の種類を変更してください。" :
                !string.IsNullOrEmpty(session.MissingCells) ? "未収録セル：" + session.MissingCells :
                $"担当　{session.Employee.name}　／　交流　{session.Interaction.name}";
            Caption(Area(nav, "Summary", .19f, .08f, .56f, .84f), DeskError ?? status, 19, Paper);
            Sign(Area(nav, "TurnAway", .77f, .18f, .2f, .64f), "見送る", Pine, () => { if (revision.HasValue) serviceV2.TurnAway(revision.Value); else service.TurnAway(); });
        }

        private void Pager(RectTransform desk, string name, float y, int index, int count, Action<int> select)
        {
            Sign(Area(desk, name + "Previous", .065f, y, .13f, .07f), "＜", Paper,
                () => select((index + count - 1) % count));
            Sign(Area(desk, name + "Next", .805f, y, .13f, .07f), "＞", Paper,
                () => select((index + 1) % count));
        }
    }
}
