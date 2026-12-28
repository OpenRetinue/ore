// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Narrative.Quests;

[JsonSerializable(typeof(QuestEntry))]
internal sealed partial class QuestForms : JsonSerializerContext;
